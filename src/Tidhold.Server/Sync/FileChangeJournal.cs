using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Sync;

/// <summary>
/// Notes which paths of each home changed, for the clients that keep a copy of it (ADR 0059). A line is written once the
/// disk has changed, so a client that reads it finds the new state. A stop between the two loses the line: the full listing
/// that clients make at regular intervals finds that change.
/// </summary>
internal sealed class FileChangeJournal(TidholdDbContext database, SyncSignals signals, IOptions<SyncOptions> options, TimeProvider clock)
{
    private static StringComparison NameComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Notes that something happened at each path. Not cancelled with the request: the disk has changed already.</summary>
    public async Task RecordAsync(Guid ownerId, params IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        database.FileChanges.AddRange(paths.Select(path => new FileChange { OwnerId = ownerId, Path = path, Mark = NewMark(), At = now }));
        await database.SaveIgnoringGoneRowsAsync(CancellationToken.None).ConfigureAwait(false);
        signals.Changed(ownerId, paths);
    }

    /// <summary>Notes an upload, with the date the file had on the computer it came from when the client gave it.</summary>
    public async Task RecordUploadAsync(Guid ownerId, string path, string tag, DateTimeOffset? originalDate)
    {
        await database.FileOrigins.Where(origin => origin.OwnerId == ownerId && origin.Path == path).ExecuteDeleteAsync(CancellationToken.None).ConfigureAwait(false);
        if (originalDate is { } date)
        {
            database.FileOrigins.Add(new FileOrigin { OwnerId = ownerId, Path = path, Tag = tag, ModifiedAt = date });
        }

        await RecordAsync(ownerId, path).ConfigureAwait(false);
    }

    /// <summary>Notes a move, and keeps the original dates on the files that moved.</summary>
    public async Task RecordMoveAsync(Guid ownerId, string from, string to)
    {
        foreach (var origin in await OriginsAtOrBelowAsync(ownerId, from).ConfigureAwait(false))
        {
            origin.Path = to + origin.Path[from.Length..];
        }

        await RecordAsync(ownerId, from, to).ConfigureAwait(false);
    }

    /// <summary>Notes that an entry is gone, with everything below it.</summary>
    public async Task RecordRemovalAsync(Guid ownerId, string path)
    {
        database.FileOrigins.RemoveRange(await OriginsAtOrBelowAsync(ownerId, path).ConfigureAwait(false));
        await RecordAsync(ownerId, path).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes the oldest lines of each account, past the retention or over the most kept, but never its last one: it is where
    /// the clients that are up to date stand. Lines go from the oldest up to a number, whatever their dates, so that a clock set
    /// back cannot take a line out of the middle.
    /// </summary>
    public async Task PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var expiry = clock.GetUtcNow().AddDays(-options.Value.JournalRetentionDays);
        foreach (var owner in await database.FileChanges.Select(change => change.OwnerId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            var lines = database.FileChanges.Where(change => change.OwnerId == owner);
            if (await lines.MaxAsync(change => (long?)change.Id, cancellationToken).ConfigureAwait(false) is not { } last)
            {
                // The account was deleted since the list was read, and its lines with it.
                continue;
            }

            var firstRecent = await lines.Where(change => change.At >= expiry).MinAsync(change => (long?)change.Id, cancellationToken).ConfigureAwait(false);
            var firstWithinCount = await lines.OrderByDescending(change => change.Id)
                .Skip(options.Value.MaximumJournalLines - 1)
                .Select(change => (long?)change.Id)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            var firstKept = Math.Max(firstRecent ?? last, firstWithinCount ?? 0);
            await lines.Where(change => change.Id < firstKept).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The place of a client that is up to date now. An account whose files never changed gets its first line.</summary>
    public async Task<SyncCursor> LatestAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        if (await FindLastAsync(ownerId, cancellationToken).ConfigureAwait(false) is { } last)
        {
            return last;
        }

        await RecordAsync(ownerId, string.Empty).ConfigureAwait(false);
        return await FindLastAsync(ownerId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The journal of account {ownerId} has no line after one was written.");
    }

    /// <summary>The original date of one file, by path and tag.</summary>
    public Task<IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset>> OriginalDateAsync(Guid ownerId, string path, CancellationToken cancellationToken) =>
        ReadDatesAsync(database.FileOrigins.Where(origin => origin.OwnerId == ownerId && origin.Path == path), cancellationToken);

    /// <summary>The original dates of the files at these paths, by path and tag.</summary>
    // One parameter for all the paths: with one for each, every new number of paths would be another statement to prepare.
    public Task<IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset>> OriginalDatesAsync(Guid ownerId, string[] paths, CancellationToken cancellationToken) =>
        ReadDatesAsync(database.FileOrigins.Where(origin => origin.OwnerId == ownerId && EF.Parameter(paths).Contains(origin.Path)), cancellationToken);

    private static async Task<IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset>> ReadDatesAsync(IQueryable<FileOrigin> origins, CancellationToken cancellationToken)
    {
        var found = await origins.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.GroupBy(origin => (origin.Path, origin.Tag)).ToDictionary(group => group.Key, group => group.First().ModifiedAt);
    }

    private async Task<SyncCursor?> FindLastAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var last = await database.FileChanges.AsNoTracking()
            .Where(change => change.OwnerId == ownerId)
            .OrderByDescending(change => change.Id)
            .Select(change => new { change.Id, change.Mark })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return last is null ? null : new SyncCursor(last.Id, last.Mark);
    }

    // Windows compares names without case, so the exact comparison is made in memory there, as for shares and versions.
    private async Task<List<FileOrigin>> OriginsAtOrBelowAsync(Guid ownerId, string path)
    {
        var below = path + "/";
        var owned = database.FileOrigins.Where(origin => origin.OwnerId == ownerId);
        if (NameComparison == StringComparison.Ordinal)
        {
            owned = owned.Where(origin => origin.Path == path || origin.Path.StartsWith(below));
        }

        var found = await owned.ToListAsync(CancellationToken.None).ConfigureAwait(false);
        return [.. found.Where(origin => string.Equals(origin.Path, path, NameComparison) || origin.Path.StartsWith(below, NameComparison))];
    }

    private static long NewMark() => BinaryPrimitives.ReadInt64LittleEndian(RandomNumberGenerator.GetBytes(sizeof(long)));
}
