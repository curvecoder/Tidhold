using System.Text.Json;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>A folder to list, and what describing its files needs.</summary>
/// <param name="ReadDates">Gives the original dates of the files at these paths of the home.</param>
/// <param name="EntriesReadAtOnce">Entries described before they are sent.</param>
internal sealed record SyncTree(
    DirectoryInfo Root,
    RelativePath Path,
    FileAccessGrant Grant,
    Func<string[], Task<IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset>>> ReadDates,
    FileNameRules Rules,
    int EntriesReadAtOnce);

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
        using var lines = new MemoryStream();

        // The dates are read for a few files at a time: those of a whole home would fill the memory of a small server.
        foreach (var entries in Walk(tree).Chunk(tree.EntriesReadAtOnce))
        {
            var dates = await tree.ReadDates([.. entries.Where(found => found.Entry is { IsFolder: false }).Select(found => found.HomePath)]).ConfigureAwait(false);
            Describe(entries, dates, lines);
            await output.WriteAsync(lines.GetBuffer().AsMemory(0, (int)lines.Length), cancellationToken).ConfigureAwait(false);
            count += entries.Length;
        }

        if (await isStillThere().ConfigureAwait(false))
        {
            await WriteLineAsync(output, new { complete = count }, cancellationToken).ConfigureAwait(false);
        }
    }

    // Replaces what the buffer holds: one write for many short lines.
    private static void Describe(Found[] entries, IReadOnlyDictionary<(string Path, string Tag), DateTimeOffset> dates, MemoryStream lines)
    {
        lines.SetLength(0);
        foreach (var found in entries)
        {
            JsonSerializer.Serialize(lines, found.Entry is { } entry ? SyncEntry.Of(entry, found.Path, found.HomePath, dates) : SyncEntry.Unavailable(found.Path), JsonSerializerOptions.Web);
            lines.Write(NewLine);
        }
    }

    private static IEnumerable<Found> Walk(SyncTree tree)
    {
        var waiting = new Stack<(DirectoryInfo Folder, RelativePath Path)>([(tree.Root, tree.Path)]);
        while (waiting.TryPop(out var next))
        {
            foreach (var found in ReadFolder(next.Folder, next.Path, tree))
            {
                if (found.Below is { } below)
                {
                    waiting.Push(below);
                }

                yield return found;
            }
        }
    }

    private static IReadOnlyList<Found> ReadFolder(DirectoryInfo folder, RelativePath path, SyncTree tree)
    {
        try
        {
            return [.. EntriesOf(folder, tree).OrderBy(info => info.Name, StringComparer.Ordinal).Select(info => Read(info, path, tree))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Deleted since its parent was read, or refused to the server. Its content is unknown, which is not the same as empty.
            return [new Found(path.Value)];
        }
    }

    // The folder around a file shared on its own is not read: only that file is told.
    private static IEnumerable<FileSystemInfo> EntriesOf(DirectoryInfo folder, SyncTree tree) =>
        tree.Grant.OnlyEntry is { } name ? new[] { new FileInfo(System.IO.Path.Combine(folder.FullName, name)) }.Where(file => file.Exists) : folder.EnumerateFileSystemInfos();

    private static Found Read(FileSystemInfo info, RelativePath parent, SyncTree tree)
    {
        // Links and names Tidhold does not open are on the disk all the same: the client must not think they were deleted.
        if (info.LinkTarget is not null
            || parent.Append(info.Name, tree.Rules).Path is not { } path
            || !string.Equals(path.Name, info.Name, StringComparison.Ordinal))
        {
            return new Found(parent.IsRoot ? info.Name : $"{parent.Value}/{info.Name}");
        }

        try
        {
            return new Found(path.Value, tree.Grant.HomePathOf(path), FileEntry.Of(info), info is DirectoryInfo folder ? (folder, path) : null);
        }
        catch (FileNotFoundException)
        {
            // Gone while the folder was read. The journal tells the client what became of it.
            return new Found(path.Value);
        }
    }

    private static async Task WriteLineAsync<T>(Stream output, T value, CancellationToken cancellationToken)
    {
        await output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(value, JsonSerializerOptions.Web), cancellationToken).ConfigureAwait(false);
        await output.WriteAsync(NewLine, cancellationToken).ConfigureAwait(false);
    }

    // An entry without a description cannot be read or opened.
    private sealed record Found(string Path, string HomePath = "", FileEntry? Entry = null, (DirectoryInfo Folder, RelativePath Path)? Below = null);
}
