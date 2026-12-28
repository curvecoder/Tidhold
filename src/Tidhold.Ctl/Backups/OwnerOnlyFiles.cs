using System.Runtime.InteropServices;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Creates folders and files that only their owner can open, whatever the umask: copies hold every family file, and
/// runuser keeps the umask of root, 022, which would make them readable by every account (ADR 0050).
/// </summary>
internal static class OwnerOnlyFiles
{
    private const UnixFileMode FolderMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>
    /// Creates the folder and those above it that are missing, each one with the owner's rights only. .NET applies the
    /// mode to the last folder alone, and gives the others the umask's.
    /// </summary>
    public static void CreateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Directory.Exists(full))
        {
            return;
        }

        if (Path.GetDirectoryName(full) is { } parent)
        {
            CreateDirectory(parent);
        }

        Directory.CreateDirectory(full, FolderMode);
    }

    /// <summary>
    /// Narrows the umask of this process to the owner, so that the files SQLite creates beside a copied database, and any
    /// folder made by a library, are closed to other accounts too. runuser keeps the umask of root, 022.
    /// </summary>
    public static void RestrictToOwner()
    {
        if (OperatingSystem.IsLinux())
        {
            _ = SetMask(OwnerOnlyMask);
        }
    }

    /// <summary>
    /// Sets the usual umask, 022, for the commands that install a release. A root whose own umask is 027 or 077 would
    /// otherwise install files the account of the server cannot read, and every update would fail its checks.
    /// </summary>
    public static void AllowReading()
    {
        if (OperatingSystem.IsLinux())
        {
            _ = SetMask(ReadableMask);
        }
    }

    /// <summary>Writes what the system still holds in memory to every disk, on Linux.</summary>
    public static void FlushDisks()
    {
        if (OperatingSystem.IsLinux())
        {
            FlushAll();
        }
    }

    [DllImport("libc", EntryPoint = "sync")]
    private static extern void FlushAll();

    // 022: no writing for the group and the others.
    private const uint ReadableMask = 0x12;

    // 077: no right for the group and the others.
    private const uint OwnerOnlyMask = 0x3F;

    [DllImport("libc", EntryPoint = "umask")]
    private static extern uint SetMask(uint mask);

    /// <summary>
    /// Opens a new file for writing. It fails when anything, a link included, already has that name, so a link is never
    /// followed.
    /// </summary>
    /// <param name="path">The file to create.</param>
    /// <param name="readOnly">Leaves out the owner's write right, for a copy of a source the owner could not write either.</param>
    public static FileStream CreateNew(string path, bool readOnly = false)
    {
        var options = new FileStreamOptions { Mode = System.IO.FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.Asynchronous };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = readOnly ? UnixFileMode.UserRead : FileMode;
        }

        return new FileStream(path, options);
    }

    /// <summary>Whether the owner may write the file, read as its mode. Always true on Windows, where modes do not exist.</summary>
    public static bool IsWritableByOwner(string path) =>
        OperatingSystem.IsWindows() || File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserWrite);
}
