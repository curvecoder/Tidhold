using System.Text.Json;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>A folder to list, and what describing its files needs.</summary>
internal sealed record SyncTree(
    DirectoryInfo Root, RelativePath Path, FileAccessGrant Grant, IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset> Dates, FileNameRules Rules);

/// <summary>Writes a folder and everything below it, one JSON object per line.</summary>
internal static class SyncTreeWriter
{
    private static readonly byte[] NewLine = "\n"u8.ToArray();

    /// <summary>
    /// Writes the cursor, the entries, then a last line that says the listing is complete. That line is left out when
    /// <paramref name="isStillThere"/> says the disk went away or the home moved meanwhile. What cannot be read or opened is
    /// listed as <c>unavailable</c>, so that a client never takes it for deleted.
    /// </summary>
    public static async Task WriteAsync(Stream output, SyncTree tree, SyncCursor cursor, Func<Task<bool>> isStillThere, CancellationToken cancellationToken)
    {
        await WriteLineAsync(output, new { cursor = cursor.ToString() }, cancellationToken).ConfigureAwait(false);
        var count = 0;
        var waiting = new Stack<(DirectoryInfo Folder, RelativePath Path)>([(tree.Root, tree.Path)]);
        while (waiting.TryPop(out var next))
        {
            foreach (var (entry, folder) in ReadFolder(next.Folder, next.Path, tree))
            {
                await WriteLineAsync(output, entry, cancellationToken).ConfigureAwait(false);
                count++;
                if (folder is { } below)
                {
                    waiting.Push(below);
                }
            }
        }

        if (await isStillThere().ConfigureAwait(false))
        {
            await WriteLineAsync(output, new { complete = count }, cancellationToken).ConfigureAwait(false);
        }
    }

    private static IReadOnlyList<(SyncEntry Entry, (DirectoryInfo Folder, RelativePath Path)? Below)> ReadFolder(DirectoryInfo folder, RelativePath path, SyncTree tree)
    {
        try
        {
            return [.. EntriesOf(folder, tree).OrderBy(info => info.Name, StringComparer.Ordinal).Select(info => Read(info, path, tree))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Deleted since its parent was read, or refused to the server. Its content is unknown, which is not the same as empty.
            return [(SyncEntry.Unavailable(path.Value), null)];
        }
    }

    // The folder around a file shared on its own is not read: only that file is told.
    private static IEnumerable<FileSystemInfo> EntriesOf(DirectoryInfo folder, SyncTree tree) =>
        tree.Grant.OnlyEntry is { } name ? new[] { new FileInfo(System.IO.Path.Combine(folder.FullName, name)) }.Where(file => file.Exists) : folder.EnumerateFileSystemInfos();

    private static (SyncEntry Entry, (DirectoryInfo Folder, RelativePath Path)? Below) Read(FileSystemInfo info, RelativePath parent, SyncTree tree)
    {
        // Links and names Tidhold does not open are on the disk all the same: the client must not think they were deleted.
        if (info.LinkTarget is not null
            || parent.Append(info.Name, tree.Rules).Path is not { } path
            || !string.Equals(path.Name, info.Name, StringComparison.Ordinal))
        {
            return (SyncEntry.Unavailable(parent.IsRoot ? info.Name : $"{parent.Value}/{info.Name}"), null);
        }

        try
        {
            return (SyncEntry.Of(FileEntry.Of(info), path.Value, tree.Grant.HomePathOf(path), tree.Dates), info is DirectoryInfo folder ? (folder, path) : null);
        }
        catch (FileNotFoundException)
        {
            // Gone while the folder was read. The journal tells the client what became of it.
            return (SyncEntry.Unavailable(path.Value), null);
        }
    }

    private static async Task WriteLineAsync<T>(Stream output, T value, CancellationToken cancellationToken)
    {
        await output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(value, JsonSerializerOptions.Web), cancellationToken).ConfigureAwait(false);
        await output.WriteAsync(NewLine, cancellationToken).ConfigureAwait(false);
    }
}
