using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Calendars;
using Tidhold.Server.Data;
using Tidhold.Server.Sync;

namespace Tidhold.Server.Files;

/// <summary>Deletes the trash entries whose retention has passed and tidies what a stop left half-way (ADR 0019).</summary>
internal sealed partial class TrashPurger(
    TidholdDbContext database,
    TrashStore trash,
    PimCollectionTrash collections,
    FileVersionStore versions,
    FileChangeJournal journal,
    PartialUploadStore partialUploads,
    IOptions<TrashOptions> options,
    IOptions<VersionsOptions> versionOptions,
    TimeProvider clock,
    ILogger<TrashPurger> logger)
{
    /// <summary>Deletes the expired entries, a batch at a time. An entry that cannot be deleted waits for the next pass.</summary>
    public async Task PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var expiry = clock.GetUtcNow().AddDays(-settings.RetentionDays);
        var locations = (await AvailableLocationsAsync(cancellationToken).ConfigureAwait(false)).Keys.ToList();

        // Deleted entries leave the query, so only those that failed stay in front of it: skipping them reads the next ones.
        var failed = 0;
        while (true)
        {
            var batch = await database.TrashItems.AsNoTracking()
                .Where(item => item.DeletedAt < expiry && locations.Contains(item.LocationId))
                .OrderBy(item => item.DeletedAt)
                .ThenBy(item => item.Id)
                .Skip(failed)
                .Take(settings.PurgeBatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var item in batch)
            {
                failed += await DeleteExpiredAsync(item, cancellationToken).ConfigureAwait(false) ? 0 : 1;
            }

            if (batch.Count < settings.PurgeBatchSize)
            {
                break;
            }
        }

        await PurgeExpiredVersionsAsync(locations, cancellationToken).ConfigureAwait(false);
        await journal.PurgeExpiredAsync(cancellationToken).ConfigureAwait(false);
        await partialUploads.PurgeExpiredAsync(cancellationToken).ConfigureAwait(false);

        // Calendars and address books live in the database: no disk can be missing, they expire on the same retention (ADR 0048).
        var purged = await collections.PurgeExpiredAsync(expiry, settings.PurgeBatchSize, cancellationToken).ConfigureAwait(false);
        if (purged > 0)
        {
            LogExpiredCollectionsDeleted(purged);
        }
    }

    // Versions are kept in the trash folders and expire the same way, on their own retention (ADR 0028).
    private async Task PurgeExpiredVersionsAsync(List<Guid> locations, CancellationToken cancellationToken)
    {
        var expiry = clock.GetUtcNow().AddDays(-versionOptions.Value.RetentionDays);
        var batchSize = options.Value.PurgeBatchSize;
        var failed = 0;
        while (true)
        {
            var batch = await database.FileVersions.AsNoTracking()
                .Where(version => version.ReplacedAt < expiry && locations.Contains(version.LocationId))
                .OrderBy(version => version.ReplacedAt)
                .ThenBy(version => version.Id)
                .Skip(failed)
                .Take(batchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var version in batch)
            {
                failed += await DeleteExpiredAsync(version, cancellationToken).ConfigureAwait(false) ? 0 : 1;
            }

            if (batch.Count < batchSize)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Removes the copies of restores and the entry folders without a row that a stop left behind. Call it only while no request
    /// runs, at start: a delete creates its folder just before its row. Only folders named like a user and an entry are touched,
    /// never through a link, so a <c>trash</c> folder that was on the disk before Tidhold keeps its content.
    /// </summary>
    public async Task RemoveLeftoversAsync(CancellationToken cancellationToken)
    {
        // Versions of files have their folders next to the trash entries, and are kept as well.
        var known = await IdsAsync(database.TrashItems.Select(item => item.Id).Union(database.FileVersions.Select(version => version.Id)), cancellationToken).ConfigureAwait(false);
        var owners = await IdsAsync(database.Users.Select(user => user.Id), cancellationToken).ConfigureAwait(false);
        foreach (var root in (await AvailableLocationsAsync(cancellationToken).ConfigureAwait(false)).Values)
        {
            var folder = Path.Combine(root, TrashStore.Folder);
            if (!Directory.Exists(folder) || FileAccessPolicy.HasLinkBelow(root, folder))
            {
                continue;
            }

            var restoring = Path.Combine(folder, TrashStore.RestoringFolder);
            if (Directory.Exists(restoring) && !FileAccessPolicy.HasLinkBelow(root, restoring))
            {
                Remove(restoring);
            }

            foreach (var leftover in Directory.EnumerateDirectories(folder)
                .Where(owner => owners.Contains(Path.GetFileName(owner)) && !FileAccessPolicy.HasLinkBelow(root, owner))
                .SelectMany(Directory.EnumerateDirectories)
                .Where(entry => Guid.TryParseExact(Path.GetFileName(entry), "N", out var id) && !known.Contains(id.ToString("N")))
                .Where(entry => !FileAccessPolicy.HasLinkBelow(root, entry))
                .ToList())
            {
                Remove(leftover);
            }
        }
    }

    private static async Task<HashSet<string>> IdsAsync(IQueryable<Guid> ids, CancellationToken cancellationToken) =>
        (await ids.ToListAsync(cancellationToken).ConfigureAwait(false)).Select(id => id.ToString("N")).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private async Task<Dictionary<Guid, string>> AvailableLocationsAsync(CancellationToken cancellationToken) =>
        (await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false))
            .Where(StorageLocationCatalog.IsAvailable)
            .ToDictionary(location => location.Id, location => location.RootPath);

    private void Remove(string folder)
    {
        try
        {
            FolderTreeRemover.Delete(folder);
            LogLeftoverRemoved(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The server must start even when a leftover is held open. It only takes disk space until the next start.
            LogLeftoverKept(exception, folder);
        }
    }

    private async Task<bool> DeleteExpiredAsync(TrashItem item, CancellationToken cancellationToken)
    {
        try
        {
            // A disk gone in the meantime keeps the entry, and counts it as failed so the next batch moves past it.
            if (!await trash.DeleteForeverAsync(item, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            LogExpiredDeleted(item.Id, item.Path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file held open, a permission the server lacks or a link on the way: the entry stays and the next pass tries again.
            LogExpiredNotDeleted(exception, item.Id, item.Path);
            return false;
        }
    }

    private async Task<bool> DeleteExpiredAsync(FileVersion version, CancellationToken cancellationToken)
    {
        try
        {
            // A disk gone in the meantime keeps the version, and counts it as failed so the next batch moves past it.
            if (!await versions.DeleteAsync(version, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            LogVersionExpired(version.Id, version.Path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file held open, a permission the server lacks or a link on the way: the version stays and the next pass tries again.
            LogVersionNotDeleted(exception, version.Id, version.Path);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} calendars and address books expired in the trash and were deleted.")]
    private partial void LogExpiredCollectionsDeleted(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Version {Id} of {Path} expired and was deleted.")]
    private partial void LogVersionExpired(Guid id, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Version {Id} of {Path} expired but could not be deleted. The next pass tries again.")]
    private partial void LogVersionNotDeleted(Exception exception, Guid id, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Trash entry {Id} ({Path}) expired and was deleted.")]
    private partial void LogExpiredDeleted(Guid id, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Trash entry {Id} ({Path}) expired but could not be deleted. The next pass tries again.")]
    private partial void LogExpiredNotDeleted(Exception exception, Guid id, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Path}, left in the trash by a stop.")]
    private partial void LogLeftoverRemoved(string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove {Path}, left in the trash by a stop. The next start tries again.")]
    private partial void LogLeftoverKept(Exception exception, string path);
}

/// <summary>Tidies the trash at start, then deletes the expired entries at the configured interval.</summary>
internal sealed partial class TrashPurgeWorker(
    IServiceScopeFactory scopes, IOptions<TrashOptions> options, TimeProvider clock, ILogger<TrashPurgeWorker> logger) : BackgroundService
{
    // Runs before the server answers, so that no delete is under way while folders without a row are removed.
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await RunAsync(purger => purger.RemoveLeftoversAsync(cancellationToken)).ConfigureAwait(false);
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PurgeInterval, clock);
        do
        {
            await RunAsync(purger => purger.PurgeExpiredAsync(stoppingToken)).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private async Task RunAsync(Func<TrashPurger, Task> pass)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                await pass(scope.ServiceProvider.GetRequiredService<TrashPurger>()).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException or IOException or UnauthorizedAccessException)
            {
                // A busy database or an unreadable folder must not stop the server. The entries wait for the next pass.
                LogPassFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A pass over the trash failed. The next pass tries again.")]
    private partial void LogPassFailed(Exception exception);
}
