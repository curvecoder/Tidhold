using System.Globalization;
using FileForge.IO;

namespace Tidhold.Sync.Local;

/// <summary>
/// The synchronised folder on the disk. Nothing is ever overwritten or erased here: a replaced or deleted entry goes to the
/// trash of the folder by a rename, and what was moved is checked again afterwards, so that a change made in the last
/// instant is found and put back.
/// </summary>
/// <param name="root">Path of the folder.</param>
/// <param name="names">What the names may be.</param>
/// <param name="clock">Clock of the computer.</param>
/// <param name="readMounts">Where the disks are mounted, or null to ask the system.</param>
internal sealed class SyncFolder(string root, LocalNames names, TimeProvider clock, Func<IEnumerable<string>>? readMounts = null)
{
    /// <summary>Folder the synchronisation keeps for itself, at the top of the synchronised one.</summary>
    public const string OwnFolderName = ".tidhold-sync";

    private const string IdentityFile = "folder-id";
    private const string MarkFile = "mark";
    private const string TrashDayFormat = "yyyy-MM-dd";

    public string Root { get; } = Path.GetFullPath(root);

    /// <summary>Folders the user keeps out of the synchronisation. They stay as they are on both sides.</summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];

    public bool IsExcluded(string path) => Excluded.Any(folder => string.Equals(path, folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The day written on what goes to the trash: the later one of the computer and of the server. A clock that is years
    /// behind, on either side, would have the trash emptied at once.
    /// </summary>
    public DateOnly Today { get; set; } = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    /// <summary>
    /// The mark of the last round that changed something, also kept in the database, or null. The two differ when one of them
    /// comes from a backup.
    /// </summary>
    public string? ReadMark()
    {
        var file = Path.Combine(OwnFolder, MarkFile);
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

    public void WriteMark(string mark)
    {
        RefuseLink(OwnFolder);
        AtomicFileWriter.WriteAllText(Path.Combine(OwnFolder, MarkFile), mark);
    }

    /// <summary>
    /// The folders below this one where another disk is mounted. They are left alone: without their disk, they would look
    /// emptied by the user. On Windows they are recognised while the folder is read.
    /// </summary>
    public IReadOnlySet<string> ReadOtherDisks()
    {
        var mounts = readMounts?.Invoke() ?? (OperatingSystem.IsWindows() ? [] : DriveInfo.GetDrives().Select(drive => drive.RootDirectory.FullName));
        return mounts.Select(Path.TrimEndingDirectorySeparator).Where(mount => mount.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
    }

    private string OwnFolder => Path.Combine(Root, OwnFolderName);

    private string Trash => Path.Combine(OwnFolder, "trash");

    private string Incoming => Path.Combine(OwnFolder, "incoming");

    /// <summary>
    /// The identity written in the folder, or null when it is not there. A folder without the identity it should have is the
    /// empty place an absent disk is mounted on, or another folder: every file would look deleted.
    /// </summary>
    public string? ReadIdentity()
    {
        var file = Path.Combine(OwnFolder, IdentityFile);
        return !IsLink(OwnFolder) && File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }

    public string CreateIdentity()
    {
        RefuseLink(OwnFolder);
        Directory.CreateDirectory(OwnFolder);
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(OwnFolder, FileAttributes.Directory | FileAttributes.Hidden);
        }
        else
        {
            // It receives copies of files whose own rights may keep other users out.
            File.SetUnixFileMode(OwnFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var identity = Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(OwnFolder, IdentityFile), identity);
        return identity;
    }

    public string FullPathOf(string path) =>
        names.CanHold(path) ? Path.Combine([Root, .. path.Split('/')]) : throw new SyncException($"The name {path} cannot be used on this computer.");

    /// <summary>What a file is, by its length and the date of its last write.</summary>
    public static string StampOf(FileInfo file) => string.Create(CultureInfo.InvariantCulture, $"{file.Length}-{file.LastWriteTimeUtc.Ticks}");

    /// <summary>The length a stamp tells, or 0 when it is empty.</summary>
    public static long LengthOf(string stamp) => long.TryParse(stamp.Split('-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var length) ? length : 0;

    /// <summary>The stamp of the file at a path, or empty when nothing stands there. A folder or a link is refused.</summary>
    public string CurrentStamp(string path)
    {
        RefuseLinks(path);
        var full = FullPathOf(path);
        if (Directory.Exists(full))
        {
            throw new SyncException($"{path} is now a folder.");
        }

        var file = new FileInfo(full);
        return file.Exists ? StampOf(file) : string.Empty;
    }

    /// <summary>A new file beside the others, where a download is written before it takes its place.</summary>
    public string NewIncomingFile()
    {
        MakeOwn(Incoming);
        return Path.Combine(Incoming, Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// Puts a downloaded file in its place. The file it replaces must still have <paramref name="expected"/>, or nothing may
    /// stand there when it is empty. Returns the stamp of the new file, or null when the place changed meanwhile.
    /// </summary>
    public string? Place(string incoming, string path, string expected)
    {
        RefuseLinks(path);
        var target = FullPathOf(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target) ?? Root);
        string? trashed = null;
        if (expected.Length > 0)
        {
            if (!File.Exists(target))
            {
                return null;
            }

            CopyRightsOf(target, incoming);
            trashed = Trashed(path, expected);
            if (trashed is null)
            {
                return null;
            }
        }

        // Read before the move: what another program writes in the file right after it must look like a change.
        var stamp = StampOf(new FileInfo(incoming));
        try
        {
            File.Move(incoming, target, overwrite: false);
        }
        catch (IOException) when (File.Exists(target) || Directory.Exists(target))
        {
            // Another program wrote there in the last instant. Its file stays, and the next round compares both.
            return null;
        }
        catch (Exception exception) when (trashed is not null && (exception is IOException or UnauthorizedAccessException))
        {
            // The new file is open in another program. Without the old one in its place, it would look deleted by the user.
            File.Move(trashed, target, overwrite: false);
            throw;
        }

        return stamp;
    }

    /// <summary>
    /// Moves a file to the trash if it still has <paramref name="expected"/>. It is checked after the move: a program that
    /// wrote it just before gets its file back.
    /// </summary>
    public bool MoveToTrash(string path, string expected) => Trashed(path, expected) is not null;

    // The path of the file in the trash, or null when it stayed.
    private string? Trashed(string path, string expected)
    {
        RefuseLinks(path);
        var source = FullPathOf(path);
        if (!File.Exists(source))
        {
            return null;
        }

        var trashed = NewTrashPath(path);
        File.Move(source, trashed);
        if (string.Equals(StampOf(new FileInfo(trashed)), expected, StringComparison.Ordinal))
        {
            return trashed;
        }

        // Without overwriting: if yet another file came, the one in the trash is still there.
        File.Move(trashed, source, overwrite: false);
        return null;
    }

    /// <summary>Moves a folder to the trash when it holds nothing but ignored names. False when something else is in it.</summary>
    public bool MoveEmptyFolderToTrash(string path)
    {
        RefuseLinks(path);
        var source = FullPathOf(path);
        if (!Directory.Exists(source))
        {
            return true;
        }

        if (Directory.EnumerateFileSystemEntries(source).Any(entry => !names.IsIgnored(Path.GetFileName(entry))))
        {
            return false;
        }

        var trashed = NewTrashPath(path);
        Directory.Move(source, trashed);
        if (!Directory.EnumerateFileSystemEntries(trashed).Any(entry => !names.IsIgnored(Path.GetFileName(entry))))
        {
            return true;
        }

        // A file was saved there in the last instant.
        Directory.Move(trashed, source);
        return false;
    }

    /// <summary>
    /// Whether something stands at a path under exactly this name. Windows answers for <c>a.txt</c> when asked for
    /// <c>A.txt</c>, which hides a rename that only changes the case.
    /// </summary>
    public bool Holds(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Path.Exists(FullPathOf(path));
        }

        var parent = Root;
        foreach (var name in path.Split('/'))
        {
            if (!Directory.Exists(parent) || !Directory.EnumerateFileSystemEntries(parent, name).Any(entry => string.Equals(Path.GetFileName(entry), name, StringComparison.Ordinal)))
            {
                return false;
            }

            parent = Path.Combine(parent, name);
        }

        return true;
    }

    /// <summary>Gives a new copy the rights of the file it stands for: private stays private, a script stays executable.</summary>
    public void CopyRights(string path, string to) => CopyRightsOf(FullPathOf(path), to);

    /// <summary>Gives an entry a name that tells of the conflict, and returns that name as a path.</summary>
    public string SetAside(string path, string computer)
    {
        RefuseLinks(path);
        var source = FullPathOf(path);
        var (isFolder, time, number) = (Directory.Exists(source), clock.GetLocalNow(), 1);
        var candidate = ConflictName.Of(path, isFolder, computer, time, number);
        while (Path.Exists(FullPathOf(candidate)))
        {
            number++;
            candidate = ConflictName.Of(path, isFolder, computer, time, number);
        }

        Directory.Move(source, FullPathOf(candidate));
        return candidate;
    }

    /// <summary>
    /// Ends a conflict: the copy set aside takes back its first name, or goes to the trash. What is replaced goes to the
    /// trash too. False when a file changed meanwhile, or when the copy is the last version left.
    /// </summary>
    public bool EndConflict(string path, bool keepCopy)
    {
        if (ConflictName.OriginalOf(path) is not { } original || CurrentStamp(path) is not { Length: > 0 } stamp)
        {
            return false;
        }

        if (keepCopy)
        {
            return Place(FullPathOf(path), original, CurrentStamp(original)) is not null;
        }

        return Path.Exists(FullPathOf(original)) && MoveToTrash(path, stamp);
    }

    public void CreateFolder(string path)
    {
        RefuseLinks(path);
        Directory.CreateDirectory(FullPathOf(path));
    }

    /// <summary>
    /// Deletes what the trash kept for longer than <paramref name="days"/>, and the downloads left by a crash. Returns the
    /// days it could not delete, or that hold a file written since: a program that had it open still works on it.
    /// </summary>
    public IReadOnlyList<string> Clean(int days)
    {
        if (Directory.Exists(Incoming) && !IsLink(OwnFolder) && !IsLink(Incoming))
        {
            foreach (var file in new DirectoryInfo(Incoming).EnumerateFiles())
            {
                file.Delete();
            }
        }

        if (!Directory.Exists(Trash) || IsLink(OwnFolder) || IsLink(Trash))
        {
            return [];
        }

        var oldest = Today.AddDays(-days);
        return
        [
            .. new DirectoryInfo(Trash).EnumerateDirectories()
                .Where(folder => folder.LinkTarget is null
                    && DateOnly.TryParseExact(folder.Name, TrashDayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                    && day < oldest
                    && !Delete(folder, day))
                .Select(folder => folder.FullName),
        ];
    }

    private static bool Delete(DirectoryInfo folder, DateOnly day)
    {
        try
        {
            // Links are not entered, and deleting one leaves alone what it leads to.
            var all = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            var files = folder.EnumerateFiles("*", all).ToList();
            var end = day.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            if (files.Exists(file => file.LastWriteTimeUtc >= end && file.LastWriteTimeUtc <= DateTime.UtcNow))
            {
                return false;
            }

            foreach (var file in files.Where(file => file.IsReadOnly))
            {
                file.IsReadOnly = false;
            }

            folder.Delete(recursive: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Held open or refused. The caller reports it, and another day tries again.
            return false;
        }
    }

    // <trash>/<day>/<unique>/<name>: the day says when to clean, and two files of one name never meet.
    private string NewTrashPath(string path)
    {
        MakeOwn(Trash);
        var folder = Path.Combine(Trash, Today.ToString(TrashDayFormat, CultureInfo.InvariantCulture), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, path[(path.LastIndexOf('/') + 1)..]);
    }

    // Never makes the folder of the synchronisation itself: without it, this is the empty place of an absent disk.
    private void MakeOwn(string place)
    {
        if (!Directory.Exists(OwnFolder))
        {
            throw new FolderUnavailableException($"The folder {Root} is no longer the one that was synchronised.");
        }

        RefuseLink(OwnFolder);
        RefuseLink(place);
        Directory.CreateDirectory(place);
    }

    private static bool IsLink(string folder) => new DirectoryInfo(folder).LinkTarget is not null;

    private static void RefuseLink(string folder)
    {
        if (IsLink(folder))
        {
            throw new FolderUnavailableException($"{folder} is a link. Remove it: the synchronisation makes this folder itself.");
        }
    }

    // A link below the folder may lead anywhere. Checked before each change, since one can appear after the folder was read.
    private void RefuseLinks(string path)
    {
        var current = Root;
        foreach (var segment in path.Split('/'))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo entry = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (entry.LinkTarget is not null)
            {
                throw new SyncException($"{path} goes through a link, which is not followed.");
            }
        }
    }

    private static void CopyRightsOf(string from, string to)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(to, File.GetUnixFileMode(from));
        }
    }
}
