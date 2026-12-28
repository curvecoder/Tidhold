using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>Reads the whole synchronised folder. What cannot be read is said to be unavailable, never left out.</summary>
internal static class LocalScanner
{
    public static Dictionary<string, LocalEntry> Scan(SyncFolder folder, LocalNames names, IReadOnlySet<string> otherDisks, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, LocalEntry>(StringComparer.Ordinal);
        var waiting = new Stack<(DirectoryInfo Folder, string Path)>([(new DirectoryInfo(folder.Root), string.Empty)]);
        while (waiting.TryPop(out var next))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                foreach (var info in next.Folder.EnumerateFileSystemInfos().Where(info => !names.IsIgnored(info.Name) && (next.Path.Length > 0 || folder.IsFollowed(info.Name))))
                {
                    var path = next.Path.Length == 0 ? info.Name : $"{next.Path}/{info.Name}";
                    var entry = otherDisks.Contains(info.FullName) ? new LocalEntry(EntryKind.Unavailable) : Describe(info, path, names);
                    found[path] = entry;
                    if (entry.Kind == EntryKind.Folder && !ExclusionFilter.Any(folder.Filters, path, EntryKind.Folder))
                    {
                        waiting.Push(((DirectoryInfo)info, path));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && next.Path.Length > 0)
            {
                // A folder this account may not read, or one deleted meanwhile. What it holds is unknown. The top folder is
                // different: without it there is nothing to compare, and the caller stops the round.
                found[next.Path] = new LocalEntry(EntryKind.Unavailable);
            }
        }

        return found;
    }

    private static LocalEntry Describe(FileSystemInfo info, string path, LocalNames names)
    {
        // The server composes names (é in one character). A decomposed one would come back as a second file.
        if (info.LinkTarget is not null || !names.CanHold(path) || !LocalNames.IsComposed(info.Name))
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
