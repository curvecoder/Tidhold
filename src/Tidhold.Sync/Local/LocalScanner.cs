using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>Reads the whole synchronised folder. What cannot be read is said to be unavailable, never left out.</summary>
internal static class LocalScanner
{
    public static Dictionary<string, LocalEntry> Scan(SyncFolder folder, LocalNames names, IReadOnlySet<string> otherDisks, CancellationToken cancellationToken) =>
        ScanFolders(folder, names, otherDisks, [], cancellationToken).Values.SelectMany(entries => entries).ToDictionary(StringComparer.Ordinal);

    /// <summary>What each folder holds, by its path. The top is the empty one. The folders that could not be read go to <paramref name="unread"/>.</summary>
    public static Dictionary<string, Dictionary<string, LocalEntry>> ScanFolders(SyncFolder folder, LocalNames names, IReadOnlySet<string> otherDisks, ICollection<string> unread, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, Dictionary<string, LocalEntry>>(StringComparer.Ordinal);
        var waiting = new Stack<string>([string.Empty]);
        while (waiting.TryPop(out var next))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadFolder(folder, names, otherDisks, next) is not { } entries)
            {
                found[SyncFolder.ParentOf(next)][next] = new LocalEntry(EntryKind.Unavailable);
                unread.Add(next);
                continue;
            }

            found[next] = entries;
            foreach (var (path, _) in entries.Where(entry => IsRead(folder, entry.Key, entry.Value)))
            {
                waiting.Push(path);
            }
        }

        return found;
    }

    /// <summary>Whether what a folder holds is read too.</summary>
    public static bool IsRead(SyncFolder folder, string path, LocalEntry entry) => entry.Kind == EntryKind.Folder && !ExclusionFilter.Any(folder.Filters, path, EntryKind.Folder);

    /// <summary>What one folder holds, not below, or null when it cannot be read.</summary>
    public static Dictionary<string, LocalEntry>? ReadFolder(SyncFolder folder, LocalNames names, IReadOnlySet<string> otherDisks, string path)
    {
        try
        {
            var entries = new Dictionary<string, LocalEntry>(StringComparer.Ordinal);
            var infos = new DirectoryInfo(Path.Combine(folder.Root, path)).EnumerateFileSystemInfos();
            foreach (var info in infos.Where(info => !names.IsIgnored(info.Name) && (path.Length > 0 || folder.IsFollowed(info.Name))))
            {
                var entry = path.Length == 0 ? info.Name : $"{path}/{info.Name}";
                entries[entry] = otherDisks.Contains(info.FullName) ? new LocalEntry(EntryKind.Unavailable) : Describe(info, entry, names);
            }

            return entries;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && path.Length > 0)
        {
            // A folder this account may not read, or one deleted meanwhile. What it holds is unknown. The top folder is
            // different: without it there is nothing to compare, and the caller stops the round.
            return null;
        }
    }

    // Asking where a link leads opens the file. The attributes were read with the folder, and tell which entries are worth it.
    private static bool IsLink(FileSystemInfo info) => info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.LinkTarget is not null;

    private static LocalEntry Describe(FileSystemInfo info, string path, LocalNames names)
    {
        // The server composes names (é in one character). A decomposed one would come back as a second file.
        if (IsLink(info) || !names.CanHold(path) || !LocalNames.IsComposed(info.Name))
        {
            return new LocalEntry(EntryKind.Unavailable);
        }

        if (info is not FileInfo file)
        {
            // Other programs mark their folders too, as those kept online: only the disks are left alone.
            if (OperatingSystem.IsWindows() && info.Attributes.HasFlag(FileAttributes.ReparsePoint) && WindowsVolumeMount.IsAt(info.FullName))
            {
                return new LocalEntry(EntryKind.Unavailable);
            }

            return new LocalEntry(EntryKind.Folder);
        }

        try
        {
            if (OperatingSystem.IsLinux() && file.Length == 0 && LinuxSpecialFile.IsAt(file.FullName))
            {
                return new LocalEntry(EntryKind.Unavailable);
            }

            return new LocalEntry(EntryKind.File, SyncFolder.StampOf(file));
        }
        catch (FileNotFoundException)
        {
            // Deleted since the folder was read. The next round sees it missing.
            return new LocalEntry(EntryKind.Unavailable);
        }
    }
}
