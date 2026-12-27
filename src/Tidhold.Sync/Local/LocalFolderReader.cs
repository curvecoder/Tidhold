using Tidhold.Sync.State;

namespace Tidhold.Sync.Local;

/// <summary>Reads what a folder of the computer holds, to choose what to leave out before it is synchronised.</summary>
internal static class LocalFolderReader
{
    /// <summary>Files and folders of a folder, not below, or nothing when it cannot be read.</summary>
    /// <param name="root">The folder to synchronise.</param>
    /// <param name="path">Path below it, or empty.</param>
    /// <param name="names">What the names may be.</param>
    public static IReadOnlyList<KnownEntry> Read(string root, string path, LocalNames names)
    {
        if (!Path.IsPathFullyQualified(root))
        {
            return [];
        }

        try
        {
            var folder = new DirectoryInfo(Path.Combine([root, .. path.Split('/', StringSplitOptions.RemoveEmptyEntries)]));
            return !folder.Exists ? [] : [.. folder.EnumerateFileSystemInfos()
                .Where(entry => !names.IsIgnored(entry.Name) && names.CanHold(entry.Name) && entry.LinkTarget is null)
                .Select(entry => new KnownEntry(path.Length == 0 ? entry.Name : $"{path}/{entry.Name}", entry is DirectoryInfo))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder this account may not read is not synchronised either: there is nothing to choose in it.
            return [];
        }
    }
}
