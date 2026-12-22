using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Tidhold.Server.Hosting;

/// <summary>
/// The check of request files on Linux, where the server runs in production (ADR 0040). It accepts only a plain file, owned by
/// root, that neither its group nor other accounts can change, and the same file the path names, so that a link or a file
/// swapped between the check and the opening is refused. .NET reads the permissions of a file but not its owner, so the owner
/// comes from <c>statx</c>, whose layout is the same on every Linux architecture.
/// </summary>
internal sealed class LinuxRequestFileAuthorCheck : IRequestFileAuthorCheck
{
    private const int CurrentFolder = -100;
    private const int DoNotFollowLinks = 0x100;
    private const int StatusOfTheHandle = 0x1000;
    private const uint TypeModeOwnerAndInode = 0x1 | 0x2 | 0x8 | 0x100;
    private const int TypeMask = 0xF000;
    private const int RegularFile = 0x8000;
    private const int WritableByGroupOrOthers = 0x12;

    public string? Refusal(string path, SafeFileHandle file)
    {
        if (ReadStatus(path) is not { } named)
        {
            return $"its status cannot be read (error {Marshal.GetLastPInvokeError()}).";
        }

        if ((named.Mode & TypeMask) != RegularFile)
        {
            return "it is a link or not a plain file. Links are never followed.";
        }

        if (ReadStatus(file) is not { } opened)
        {
            return $"the status of the opened file cannot be read (error {Marshal.GetLastPInvokeError()}).";
        }

        if (!opened.IsSameFileAs(named))
        {
            return "it was replaced while it was being opened.";
        }

        if (opened.Owner != 0)
        {
            return $"it belongs to the account {opened.Owner}, not to root.";
        }

        return (opened.Mode & WritableByGroupOrOthers) != 0 ? "its group or other accounts can change it." : null;
    }

    private static FileStatus? ReadStatus(string path) =>
        StatusOfPath(CurrentFolder, path, DoNotFollowLinks, TypeModeOwnerAndInode, out var status) == 0 ? status : null;

    private static FileStatus? ReadStatus(SafeFileHandle file) =>
        StatusOfHandle(file, string.Empty, StatusOfTheHandle, TypeModeOwnerAndInode, out var status) == 0 ? status : null;

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int StatusOfPath(int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out FileStatus status);

    // The descriptor goes where statx expects a folder: with an empty path, the status is that of the descriptor's own file.
    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int StatusOfHandle(SafeFileHandle folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out FileStatus status);

    /// <summary>The fields of <c>struct statx</c> the check reads, at their offsets in its 256 bytes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private readonly struct FileStatus
    {
        [FieldOffset(20)]
        private readonly uint _owner;

        [FieldOffset(28)]
        private readonly ushort _mode;

        [FieldOffset(32)]
        private readonly ulong _inode;

        [FieldOffset(136)]
        private readonly uint _deviceMajor;

        [FieldOffset(140)]
        private readonly uint _deviceMinor;

        public uint Owner => _owner;

        public int Mode => _mode;

        public bool IsSameFileAs(FileStatus other) => _inode == other._inode && _deviceMajor == other._deviceMajor && _deviceMinor == other._deviceMinor;
    }
}
