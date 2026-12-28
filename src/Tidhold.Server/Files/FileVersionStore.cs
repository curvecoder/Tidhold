using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Why a version could not be restored.</summary>
internal enum VersionRestoreFailure
{
    /// <summary>The disk that holds the version cannot be reached.</summary>
    LocationUnavailable,

    /// <summary>The content of the version is no longer on the disk. The version was dropped.</summary>
    ContentGone,

    /// <summary>The current content could not be kept as a version within the storage quota.</summary>
    NoRoomForCurrent,
}

/// <summary>A version made of a file about to be replaced.</summary>
/// <param name="IsInPlace">Whether the file still has its name as well. False when the disk has no hard links: it was then moved away.</param>
internal sealed record KeptVersion(FileVersion Version, bool IsInPlace);

/// <summary>
/// Keeps the previous contents of replaced files in the trash folder of their storage location, one folder per version
/// next to the trash entries, so that account deletion, location removal and the start-up tidying treat them alike (ADR 0028).
/// </summary>
internal sealed partial class FileVersionStore(
    TidholdDbContext database,
    TimeProvider clock,
    IOptions<VersionsOptions> options,
    StorageQuotaService quotas,
    FileReplaceGate gate,
    ILogger<FileVersionStore> logger)
{
    /// <summary>Name of the file that holds the content in the folder of a version.</summary>
    public const string ContentName = "content";

    public static string FolderOf(string locationRoot, FileVersion version) =>
        Path.Combine(TrashStore.OwnerFolderOf(locationRoot, version.OwnerId), version.Id.ToString("N"));

    public static string ContentOf(string locationRoot, FileVersion version) => Path.Combine(FolderOf(locationRoot, version), ContentName);

    /// <summary>
    /// Makes a version of the file the grant points at, just before it is replaced, and null when versions are switched off
    /// or the version does not fit in the owner's quota, and the file is then replaced without a version.
    /// </summary>
    /// <param name="grant">The file.</param>
    /// <param name="homePath">Its path in the home of its owner.</param>
    /// <param name="replacedBy">Who replaces it.</param>
    /// <param name="room">What the replace holds of the owner's quota.</param>
    /// <param name="neededBytes">What it must hold for the version to stay beside the new content.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="IOException">The file could not be kept. It is still in place and no version is recorded.</exception>
    public Task<KeptVersion?> KeepAsync(
        FileAccessGrant grant, string homePath, string replacedBy, QuotaReservation room, long neededBytes, CancellationToken cancellationToken) =>
        options.Value.Enabled ? KeepAlwaysAsync(grant, homePath, replacedBy, room, neededBytes, cancellationToken) : Task.FromResult<KeptVersion?>(null);

    /// <summary>Holds the file against other replaces until the returned object is disposed. See <see cref="FileReplaceGate"/>.</summary>
    public Task<IDisposable> HoldAsync(Guid ownerId, string homePath, CancellationToken cancellationToken) =>
        gate.EnterAsync(ownerId, homePath, cancellationToken);

    /// <summary>Puts back a version kept for a replace that then failed, so that the file is as it was.</summary>
    public Task ReturnAsync(KeptVersion kept, FileAccessGrant grant)
    {
        if (!kept.IsInPlace)
        {
            File.Move(ContentOf(grant.LocationRootPath, kept.Version), grant.FullPath, overwrite: false);
        }

        return DropAsync(kept.Version, grant.LocationRootPath);
    }

    /// <summary>Deletes the oldest versions of the file beyond the most kept per file.</summary>
    public async Task TrimAsync(Guid ownerId, string homePath, CancellationToken cancellationToken)
    {
        var extra = await database.FileVersions.AsNoTracking()
            .Where(version => version.OwnerId == ownerId && version.Path == homePath)
            .OrderByDescending(version => version.ReplacedAt)
            .ThenByDescending(version => version.Id)
            .Skip(options.Value.MaximumPerFile)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var version in extra)
        {
            try
            {
                await DeleteAsync(version, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Someone downloads this old version. The file itself was saved, which must not be reported as a failure. The
                // next replace of the file, or the end of the retention, deletes the version.
                LogVersionKept(exception, version.Id);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The version {Id} is over the most kept per file but could not be deleted yet.")]
    private partial void LogVersionKept(Exception exception, Guid id);

    /// <summary>The versions of the file, newest first.</summary>
    public Task<List<FileVersion>> ListAsync(Guid ownerId, string homePath, CancellationToken cancellationToken) =>
        database.FileVersions.AsNoTracking()
            .Where(version => version.OwnerId == ownerId && version.Path == homePath)
            .OrderByDescending(version => version.ReplacedAt)
            .ThenByDescending(version => version.Id)
            .ToListAsync(cancellationToken);

    /// <summary>The version <paramref name="id"/> when it is one of the file <paramref name="homePath"/> of <paramref name="ownerId"/>.</summary>
    public Task<FileVersion?> FindAsync(Guid ownerId, string homePath, Guid id, CancellationToken cancellationToken) =>
        database.FileVersions.AsNoTracking()
            .FirstOrDefaultAsync(version => version.Id == id && version.OwnerId == ownerId && version.Path == homePath, cancellationToken);

    /// <summary>Path of the content of the version, or null when its disk cannot be reached.</summary>
    /// <exception cref="IOException">A link is on the way to the version. It is not served through it.</exception>
    public async Task<string?> ContentPathAsync(FileVersion version, CancellationToken cancellationToken)
    {
        if (await LocationRootOfAsync(version, cancellationToken).ConfigureAwait(false) is not { } root)
        {
            return null;
        }

        TrashStore.RefuseLinks(root, FolderOf(root, version));
        return ContentOf(root, version);
    }

    /// <summary>
    /// Deletes the versions of files that are gone, deleted or replaced by another entry, so that a new file at the same path
    /// never shows them. A content the disk keeps is removed by the next start.
    /// </summary>
    public async Task ForgetAllAsync(IReadOnlyList<FileVersion> gone)
    {
        foreach (var version in gone)
        {
            try
            {
                await DeleteContentAsync(version).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The row goes anyway: the folder left behind is unknown to the database and the start-up tidying removes it.
                LogContentKept(exception, version.Id);
            }
        }

        var ids = gone.Select(version => version.Id).ToList();
        await database.FileVersions.Where(version => ids.Contains(version.Id)).ExecuteDeleteAsync(CancellationToken.None).ConfigureAwait(false);
        foreach (var owner in gone.Select(version => version.OwnerId).Distinct())
        {
            quotas.Forget(owner);
        }
    }

    /// <summary>
    /// Puts the version back as the content of the file the grant points at. The current content becomes a version itself,
    /// so a restore never loses anything. The caller holds the file and the home (<see cref="HomePathFollower"/>).
    /// </summary>
    /// <exception cref="IOException">The file system refused the restore. The file and the versions are as they were.</exception>
    public async Task<VersionRestoreFailure?> RestoreAsync(FileVersion version, FileAccessGrant grant, string homePath, string restoredBy, CancellationToken cancellationToken)
    {
        if (await LocationRootOfAsync(version, cancellationToken).ConfigureAwait(false) is not { } root)
        {
            return VersionRestoreFailure.LocationUnavailable;
        }

        TrashStore.RefuseLinks(root, FolderOf(root, version));
        var content = ContentOf(root, version);
        if (!File.Exists(content))
        {
            await DropAsync(version, root).ConfigureAwait(false);
            return VersionRestoreFailure.ContentGone;
        }

        // Another disk, after a move of the home: copied beside the file first, so that the file keeps its place until the end.
        var staging = string.Equals(root, grant.LocationRootPath, StringComparison.Ordinal) ? null : StagingFor(grant);
        try
        {
            if (staging is not null)
            {
                await CopyToDiskAsync(content, staging, cancellationToken).ConfigureAwait(false);
            }

            if (await SwapAsync(version, staging ?? content, grant, homePath, restoredBy, cancellationToken).ConfigureAwait(false) is { } failure)
            {
                return failure;
            }
        }
        finally
        {
            if (staging is not null)
            {
                File.Delete(staging);
            }
        }

        await DropAsync(version, root).ConfigureAwait(false);
        await TrimAsync(grant.OwnerId, homePath, CancellationToken.None).ConfigureAwait(false);
        return null;
    }

    // One rename puts the restored content in place: the path names the old content or the new one at any moment.
    private async Task<VersionRestoreFailure?> SwapAsync(
        FileVersion version, string content, FileAccessGrant grant, string homePath, string restoredBy, CancellationToken cancellationToken)
    {
        KeptVersion? current = null;
        if (File.Exists(grant.FullPath))
        {
            // The restored content leaves the versions as the current one joins them: only the difference needs room.
            using var room = await quotas.ReserveAsync(grant.OwnerId, 0, cancellationToken).ConfigureAwait(false);
            var difference = new FileInfo(grant.FullPath).Length - version.Size;
            current = await KeepAlwaysAsync(grant, homePath, restoredBy, room, difference, cancellationToken).ConfigureAwait(false);
            if (current is null)
            {
                return VersionRestoreFailure.NoRoomForCurrent;
            }
        }

        try
        {
            File.Move(content, grant.FullPath, overwrite: current is { IsInPlace: true });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file stays as it was: the current content goes back in place and the restored version stays listed.
            if (current is not null)
            {
                await ReturnAsync(current, grant).ConfigureAwait(false);
            }

            throw;
        }

        return null;
    }

    /// <summary>Deletes the content of the version, then its row, and false when its disk cannot be reached.</summary>
    /// <exception cref="IOException">The content could not be deleted. The version stays.</exception>
    public async Task<bool> DeleteAsync(FileVersion version, CancellationToken cancellationToken)
    {
        if (!await DeleteContentAsync(version).ConfigureAwait(false))
        {
            return false;
        }

        await database.FileVersions.Where(entry => entry.Id == version.Id).ExecuteDeleteAsync(CancellationToken.None).ConfigureAwait(false);

        // Bytes left the account: its cached usage would otherwise refuse uploads until it expires.
        quotas.Forget(version.OwnerId);
        return true;
    }

    private async Task<bool> DeleteContentAsync(FileVersion version)
    {
        if (await LocationRootOfAsync(version, CancellationToken.None).ConfigureAwait(false) is not { } root)
        {
            return false;
        }

        var folder = FolderOf(root, version);
        TrashStore.RefuseLinks(root, folder);
        if (Directory.Exists(folder))
        {
            FolderTreeRemover.Delete(folder);
        }

        return true;
    }

    private async Task<KeptVersion?> KeepAlwaysAsync(
        FileAccessGrant grant, string homePath, string replacedBy, QuotaReservation room, long neededBytes, CancellationToken cancellationToken)
    {
        // The version stays in the account's storage: when it does not fit, the file is replaced without one. The room is held
        // until the caller has counted the new content, so that another upload cannot take it in between.
        if (!await quotas.TryHoldAsync(grant.OwnerId, room, neededBytes, cancellationToken).ConfigureAwait(false))
        {
            LogNotKept(grant.OwnerId, homePath);
            return null;
        }

        var file = new FileInfo(grant.FullPath);

        var version = new FileVersion
        {
            Id = Guid.CreateVersion7(),
            OwnerId = grant.OwnerId,
            LocationId = grant.LocationId,
            Path = homePath,
            Size = file.Length,
            ModifiedAt = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
            ReplacedBy = replacedBy,
            ReplacedAt = clock.GetUtcNow(),
        };

        // The folder exists before the row, so that the start-up tidying never finds a row without its folder.
        var folder = FolderOf(grant.LocationRootPath, version);
        TrashStore.RefuseLinks(grant.LocationRootPath, folder);
        Directory.CreateDirectory(folder);
        database.FileVersions.Add(version);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        database.Entry(version).State = EntityState.Detached;
        var content = Path.Combine(folder, ContentName);
        if (HardLink.TryCreate(grant.FullPath, content))
        {
            // The file keeps its name until the new content takes it: a stop of the server in between loses nothing.
            return new KeptVersion(version, IsInPlace: true);
        }

        try
        {
            File.Move(grant.FullPath, content, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file is still in place: a version without its content would list something that was not kept.
            await DropAsync(version, grant.LocationRootPath).ConfigureAwait(false);
            throw;
        }

        return new KeptVersion(version, IsInPlace: false);
    }

    private static string StagingFor(FileAccessGrant grant) =>
        Path.Combine(Directory.CreateDirectory(Path.Combine(grant.LocationRootPath, FileEndpoints.UploadsFolder)).FullName, $"{Guid.NewGuid():N}{FileEndpoints.PartialFileExtension}");

    private static async Task CopyToDiskAsync(string source, string target, CancellationToken cancellationToken)
    {
        var reader = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (reader.ConfigureAwait(false))
        {
            var writer = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);
            await using (writer.ConfigureAwait(false))
            {
                await reader.CopyToAsync(writer, cancellationToken).ConfigureAwait(false);
                await Task.Run(() => writer.Flush(flushToDisk: true), cancellationToken).ConfigureAwait(false);
            }
        }

        File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
    }

    private async Task DropAsync(FileVersion version, string locationRoot)
    {
        await database.FileVersions.Where(entry => entry.Id == version.Id).ExecuteDeleteAsync(CancellationToken.None).ConfigureAwait(false);
        var folder = FolderOf(locationRoot, version);
        try
        {
            if (Directory.Exists(folder))
            {
                FolderTreeRemover.Delete(folder);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The row is gone: the folder only takes disk space until the next start removes it.
            LogFolderKept(exception, folder);
        }
    }

    private async Task<string?> LocationRootOfAsync(FileVersion version, CancellationToken cancellationToken)
    {
        var location = await database.StorageLocations.AsNoTracking().FirstAsync(entry => entry.Id == version.LocationId, cancellationToken).ConfigureAwait(false);
        return StorageLocationCatalog.IsAvailable(location) ? location.RootPath : null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No version of {Path} kept for account {OwnerId}: it does not fit in the storage quota.")]
    private partial void LogNotKept(Guid ownerId, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove {Folder}, left by a version. The next start removes it.")]
    private partial void LogFolderKept(Exception exception, string folder);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the content of version {Id} of a file that is gone. The next start removes it.")]
    private partial void LogContentKept(Exception exception, Guid id);
}
