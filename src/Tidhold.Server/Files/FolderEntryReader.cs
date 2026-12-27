namespace Tidhold.Server.Files;

/// <summary>Reads the entries of a folder that Tidhold can open, folders first, up to a bound.</summary>
internal static class FolderEntryReader
{
    /// <summary>What <paramref name="grant"/>, a folder to list, shows: its entries, or the one file of a share of one file (ADR 0066).</summary>
    public static (IReadOnlyList<FileEntry> Entries, bool Truncated) Read(FileAccessGrant grant, RelativePath path, FileNameRules rules, int maximum) =>
        grant.OnlyEntry is { } name
            ? (OnlyEntry(new FileInfo(Path.Combine(grant.RootPath, name))), false)
            : Read(new DirectoryInfo(grant.FullPath), path, rules, maximum);

    /// <summary>The entries of <paramref name="folder"/>, at most <paramref name="maximum"/>, and whether some were left out.</summary>
    public static (IReadOnlyList<FileEntry> Entries, bool Truncated) Read(DirectoryInfo folder, RelativePath path, FileNameRules rules, int maximum)
    {
        // Links, names the rules refuse and names not in composed form (NFC) cannot be opened through Tidhold: a path is
        // composed on the way in, so a decomposed name would lead to another entry, or to none. They are not shown either.
        var entries = folder.EnumerateFileSystemInfos()
            .Where(entry => entry.LinkTarget is null && string.Equals(path.Append(entry.Name, rules).Path?.Name, entry.Name, StringComparison.Ordinal))
            .Select(FileEntry.Of)
            .OrderByDescending(entry => entry.IsFolder)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Take(maximum + 1)
            .ToList();
        return entries.Count > maximum ? (entries[..maximum], true) : (entries, false);
    }

    // A replace leaves the path empty for a moment, after the access was checked: nothing is shown then.
    private static IReadOnlyList<FileEntry> OnlyEntry(FileInfo file)
    {
        try
        {
            return [FileEntry.Of(file)];
        }
        catch (FileNotFoundException)
        {
            return [];
        }
    }
}
