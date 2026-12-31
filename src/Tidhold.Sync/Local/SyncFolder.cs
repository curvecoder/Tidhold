using System.Globalization;
using FileForge.IO;
using Tidhold.Sync.Planning;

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
    public IReadOnlyList<string> Excluded { get; set; } = [];

    /// <summary>Patterns of the files and folders the user keeps out, wherever they are.</summary>
    public IReadOnlyList<ExclusionFilter> Filters { get; set; } = [];

    /// <summary>Whether the user or the system keeps an entry out of the synchronisation.</summary>
    public bool IsKeptOut(string path, EntryKind kind) => IsExcluded(path) || ExclusionFilter.Any(Filters, path, kind);

    /// <summary>Whether a change the system tells of is worth a round.</summary>
    /// <param name="path">What changed, from the top of the folder.</param>
    public bool IsWatched(string path) => MayBeFollowed(path) && !IsKeptOut(path, KindOnDisk(path));

    /// <summary>
    /// Whether the next round must look there. Of what is gone, nothing tells whether it was a file or a folder: a filter of the
    /// other kind may match its name. It is not worth a round of its own, as programs delete temporary files all day.
    /// </summary>
    public bool IsNoted(string path) =>
        IsWatched(path) || (KindOnDisk(path) == EntryKind.Unavailable && MayBeFollowed(path) && !ExclusionFilter.Any(Filters, ParentOf(path), EntryKind.Folder));

    private bool MayBeFollowed(string path) => !path.Split('/').Any(names.IsIgnored) && IsFollowed(path);

    /// <summary>Whether the system can be trusted to tell of every change. It misses some on a disk of the network.</summary>
    public bool CanBeWatched
    {
        get
        {
            try
            {
                return !Root.StartsWith(@"\\", StringComparison.Ordinal) && new DriveInfo(Root).DriveType != DriveType.Network;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Unknown: the whole folder is then read each time, which is slower and always right.
                return false;
            }
        }
    }

    /// <summary>The folder that holds an entry, or empty for the top.</summary>
    public static string ParentOf(string path) => path.LastIndexOf('/') is > 0 and var end ? path[..end] : string.Empty;

    private EntryKind KindOnDisk(string path)
    {
        var place = Path.Combine(Root, path);
        if (Directory.Exists(place))
        {
            return EntryKind.Folder;
        }

        return File.Exists(place) ? EntryKind.File : EntryKind.Unavailable;
    }

    public bool IsExcluded(string path) => IsLeftOut(Excluded, path) || (IsWholeDisk && IsOfTheDisk(path));

    // What the system keeps at the top of a disk: its trash and its own files. None of it is the user's to synchronise. Below
    // an ordinary folder, the same names are the user's.
    private static readonly string[] DiskEntries =
        ["$RECYCLE.BIN", "System Volume Information", "RECYCLER", "$WinREAgent", "Config.Msi", "pagefile.sys", "swapfile.sys", "hiberfil.sys", "lost+found"];

    private bool? _isWholeDisk;

    private bool IsWholeDisk => _isWholeDisk ??= IsTopOfADisk(ReadMounts());

    // The trash of a Linux desktop on a disk of its own carries the number of the user.
    private const string DiskTrashPrefix = ".Trash-";

    private bool IsOfTheDisk(string path)
    {
        var first = path.Split('/')[0];
        return DiskEntries.Contains(first, StringComparer.OrdinalIgnoreCase)
            || (first.StartsWith(DiskTrashPrefix, names.IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && first[DiskTrashPrefix.Length..].All(char.IsAsciiDigit));
    }

    /// <summary>Whether a path is one of those left out, below one of them, or the copy a conflict made of one.</summary>
    public static bool IsLeftOut(IReadOnlyList<string> leftOut, string path)
    {
        return leftOut.Any(folder => string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
            || ConflictName.IsCopyOf(path, folder, StringComparer.OrdinalIgnoreCase)
            || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether a link has the folder, of this user or of another program.</summary>
    public static bool IsLinked(string folder) => File.Exists(Path.Combine(folder, OwnFolderName, IdentityFile));

    /// <summary>Takes back the name a forgotten link gave to its folder. What its trash holds stays.</summary>
    public static void Release(string folder)
    {
        var own = Path.Combine(folder, OwnFolderName);
        if (Directory.Exists(own) && !IsLink(own))
        {
            File.Delete(Path.Combine(own, IdentityFile));
        }
    }

    /// <summary>
    /// The files at the top of the folder that are synchronised alone, or none when the whole folder is (ADR 0061). Nothing
    /// else is read or changed there.
    /// </summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>Whether a path is one the link is about. The copy a conflict made of a followed file is: it may be the last version.</summary>
    public bool IsFollowed(string path)
    {
        var first = path.Split('/')[0];
        return Files.Count == 0 || IsNamed(first) || Files.Any(file => ConflictName.IsCopyOf(first, file, names.Comparer));
    }

    /// <summary>Whether a path is a file the user chose by its name.</summary>
    public bool IsNamed(string path) => Files.Contains(path, names.Comparer);

    /// <summary>Whether an entry of the computer leads elsewhere. The name must be one this computer can hold.</summary>
    public bool LeadsElsewhere(string path)
    {
        try
        {
            return new FileInfo(Path.Combine(Root, path)).LinkTarget is not null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It cannot be read at all, which is what the user is told instead.
            return false;
        }
    }

    /// <summary>Whether a path is one of the hidden links Windows puts in the folders of a user, such as "My Music" in Documents.</summary>
    public bool IsSystemLink(string path)
    {
        // A name of the server that this computer cannot hold may lead out of the folder.
        if (!names.CanHold(path))
        {
            return false;
        }

        const FileAttributes OfSystem = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System;
        var entry = new DirectoryInfo(Path.Combine(Root, path));
        return OperatingSystem.IsWindows() && entry.Exists && entry.Attributes.HasFlag(OfSystem);
    }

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
        var mounts = ReadMounts();
        _isWholeDisk = IsTopOfADisk(mounts);
        return mounts.Where(mount => mount.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
    }

    private List<string> ReadMounts() =>
        [.. (readMounts?.Invoke() ?? (OperatingSystem.IsWindows() ? [] : DriveInfo.GetDrives().Select(drive => drive.RootDirectory.FullName))).Select(Path.TrimEndingDirectorySeparator)];

    private bool IsTopOfADisk(List<string> mounts) => string.Equals(Path.GetPathRoot(Root), Root, StringComparison.Ordinal) || mounts.Contains(Root, StringComparer.Ordinal);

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
            CloseToOthers(OwnFolder);
        }

        var identity = Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(OwnFolder, IdentityFile), identity);
        return identity;
    }

    /// <summary>Gives the folder back a name it had.</summary>
    public void WriteIdentity(string identity)
    {
        RefuseLink(OwnFolder);
        File.WriteAllText(Path.Combine(OwnFolder, IdentityFile), identity);
    }

    public string FullPathOf(string path) =>
        names.CanHold(path) ? Path.Combine([Root, .. path.Split('/')]) : throw new SyncException($"The name {path} cannot be used on this computer.");

    /// <summary>What a file is, by its length and the date of its last write.</summary>
    public static string StampOf(FileInfo file) => string.Create(CultureInfo.InvariantCulture, $"{file.Length}-{file.LastWriteTimeUtc.Ticks}");

    /// <summary>
    /// Whether a file is still the one a stamp tells, and no program has it open to write in it. Windows may give a file its new
    /// date only once the program closes it, so the stamp alone proves nothing until then.
    /// </summary>
    public static bool IsUnchanged(string file, string stamp)
    {
        if (!string.Equals(StampOf(file), stamp, StringComparison.Ordinal) || LengthOf(stamp) == 0)
        {
            return string.Equals(StampOf(file), stamp, StringComparison.Ordinal);
        }

        try
        {
            using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return string.Equals(StampOf(file), stamp, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Open to write, or gone: whatever it is, the file has to be looked at again.
            return false;
        }

        static string StampOf(string path) => new FileInfo(path) is { Exists: true } found ? SyncFolder.StampOf(found) : string.Empty;
    }

    /// <summary>The length a stamp tells, or 0 when it is empty.</summary>
    public static long LengthOf(string stamp) => long.TryParse(stamp.Split('-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var length) ? length : 0;

    /// <summary>The date a stamp tells, in the time of the world, or the first one there is when it is empty.</summary>
    public static DateTime DateOf(string stamp) =>
        long.TryParse(stamp.AsSpan(stamp.IndexOf('-', StringComparison.Ordinal) + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks <= DateTime.MaxValue.Ticks
            ? new DateTime(ticks, DateTimeKind.Utc)
            : DateTime.MinValue;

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
    /// trash too. False when a file changed meanwhile, when the copy is the last version left, or when its original is unknown.
    /// </summary>
    public bool EndConflict(string path, bool keepCopy)
    {
        if (FindOriginal(path) is not { } original || CurrentStamp(path) is not { Length: > 0 } stamp)
        {
            return false;
        }

        if (keepCopy)
        {
            return Place(FullPathOf(path), original, CurrentStamp(original)) is not null;
        }

        return Path.Exists(FullPathOf(original)) && MoveToTrash(path, stamp);
    }

    /// <summary>Whether the copy of a conflict or its original was written after a moment. A date to come tells nothing.</summary>
    public bool IsConflictWrittenSince(string path, DateTimeOffset seen)
    {
        var now = clock.GetUtcNow();
        return new[] { path, FindOriginal(path) }.OfType<string>().Any(file => new FileInfo(FullPathOf(file)) is { Exists: true } found && found.LastWriteTimeUtc > seen.UtcDateTime && found.LastWriteTimeUtc <= now.UtcDateTime);
    }

    // The name before the conflict, found beside the copy when it had to be shortened. Null when several files may be the
    // original: replacing the wrong one would lose it.
    private string? FindOriginal(string path)
    {
        if (ConflictName.OriginalOf(path) is not { } original || Path.Exists(FullPathOf(original)))
        {
            return ConflictName.OriginalOf(path);
        }

        var parent = path[..(path.LastIndexOf('/') + 1)];
        var candidates = Directory.EnumerateFiles(Path.GetDirectoryName(FullPathOf(path)) ?? Root)
            .Select(file => parent + Path.GetFileName(file))
            .Where(candidate => ConflictName.IsCopyOf(path, candidate, StringComparer.Ordinal))
            .Take(2)
            .ToList();
        return candidates.Count switch
        {
            0 => original,
            1 => candidates[0],
            _ => null,
        };
    }

    /// <summary>
    /// Gives a file or a folder another place. False when it is gone, when the new place is taken or when the folder that
    /// should hold it is missing.
    /// </summary>
    public bool Move(string from, string to)
    {
        RefuseLinks(from);
        RefuseLinks(to);
        if (!Holds(from) || Holds(to) || !Directory.Exists(Path.GetDirectoryName(FullPathOf(to))))
        {
            return false;
        }

        if (File.Exists(FullPathOf(from)))
        {
            // Never over a file another program puts there at the same instant, which a folder's move would allow on Linux.
            File.Move(FullPathOf(from), FullPathOf(to), overwrite: false);
        }
        else
        {
            Directory.Move(FullPathOf(from), FullPathOf(to));
        }

        return true;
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

    private bool Delete(DirectoryInfo folder, DateOnly day)
    {
        try
        {
            // Links are not entered, and deleting one leaves alone what it leads to.
            var all = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            var files = folder.EnumerateFiles("*", all).ToList();
            var now = clock.GetUtcNow().UtcDateTime;
            var end = day.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            if (files.Exists(file => file.LastWriteTimeUtc >= end && file.LastWriteTimeUtc <= now))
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

    private static void CloseToOthers(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A disk in exFAT or FAT32 keeps no rights: every file on it has those of its mount, the copies like the originals.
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
