using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>What is at a path now, for a client that keeps a copy of the home.</summary>
/// <param name="Path">Path from the top the app password opens, or empty for all of it.</param>
/// <param name="Kind">
/// <c>file</c>, <c>folder</c>, <c>missing</c> when nothing is there for sure, or <c>unavailable</c> when something is there, or
/// may be, that Tidhold cannot open: the client leaves its own copy, and what is below, as they are.
/// </param>
/// <param name="Tag">Entity tag of a file, the one <c>If-Match</c> compares.</param>
/// <param name="Size">Length of a file in bytes.</param>
/// <param name="ModifiedAt">The date the file had where it came from, or the date the server received it.</param>
internal sealed record SyncEntry(string Path, string Kind, string? Tag = null, long? Size = null, DateTimeOffset? ModifiedAt = null)
{
    public static SyncEntry Missing(string path) => new(path, "missing");

    public static SyncEntry Unavailable(string path) => new(path, "unavailable");

    public static SyncEntry Of(FileEntry entry, string path, string homePath, IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset> dates)
    {
        if (entry.IsFolder)
        {
            return new SyncEntry(path, "folder");
        }

        var tag = FileEntityTag.TextOf(entry.ModifiedAt, entry.Size);
        return new SyncEntry(path, "file", tag, entry.Size, dates.TryGetValue((homePath, tag), out var original) ? original : entry.ModifiedAt);
    }
}

/// <summary>Reads one entry. It says <c>missing</c> only when the disk says so, never when it could not look.</summary>
internal sealed class SyncEntryReader(FileRequestResolver resolver, FileVersionStore versions, FileChangeJournal journal)
{
    public async Task<SyncEntry> ReadAsync(HttpContext context, string path)
    {
        // Resolved like any request, so that nothing opens here that could not be opened by name.
        var (grant, relative, _) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return SyncEntry.Unavailable(path);
        }

        var homePath = grant.HomePathOf(relative);
        var (kind, info) = Look(grant.FullPath);
        if (kind == Finding.Nothing)
        {
            // A replace moves the old file away before the new one arrives. Its hold tells that moment from a deletion.
            using var held = await versions.HoldAsync(grant.OwnerId, homePath, context.RequestAborted).ConfigureAwait(false);
            (kind, info) = Look(grant.FullPath);
        }

        if (kind == Finding.Nothing || info is null)
        {
            return kind == Finding.Nothing ? SyncEntry.Missing(path) : SyncEntry.Unavailable(path);
        }

        var dates = await journal.OriginalDateAsync(grant.OwnerId, homePath, context.RequestAborted).ConfigureAwait(false);
        try
        {
            return SyncEntry.Of(FileEntry.Of(info), path, homePath, dates);
        }
        catch (FileNotFoundException)
        {
            // Deleted or replaced since the line above. The journal holds a newer line, which the client reads next.
            return SyncEntry.Unavailable(path);
        }
    }

    private static (Finding Kind, FileSystemInfo? Info) Look(string fullPath)
    {
        try
        {
            FileSystemInfo info = File.GetAttributes(fullPath).HasFlag(FileAttributes.Directory) ? new DirectoryInfo(fullPath) : new FileInfo(fullPath);
            return HasThisExactName(info) ? (Finding.Something, info) : (Finding.Nothing, null);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // The disk answered that nothing has this name.
            return (Finding.Nothing, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The disk did not answer, or refuses the server: nothing can be said of the entry.
            return (Finding.Unknown, null);
        }
    }

    // Windows finds a file under a name of another case. After a rename that only changes the case, the old name is gone.
    private static bool HasThisExactName(FileSystemInfo info) =>
        !OperatingSystem.IsWindows()
        || Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(info.FullName) ?? info.FullName, info.Name)
            .Any(entry => string.Equals(Path.GetFileName(entry), info.Name, StringComparison.Ordinal));

    private enum Finding
    {
        Nothing,
        Something,
        Unknown,
    }
}
