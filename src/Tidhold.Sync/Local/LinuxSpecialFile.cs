using System.Runtime.InteropServices;

namespace Tidhold.Sync.Local;

/// <summary>
/// Recognises pipes, sockets and devices, which .NET shows as empty files. Opening a pipe waits for another program, maybe
/// forever. The layout of <c>statx</c> is the same on every Linux architecture.
/// </summary>
internal static class LinuxSpecialFile
{
    private const int CurrentFolder = -100;
    private const int DoNotFollowLinks = 0x100;
    private const uint TypeOnly = 0x1;
    private const int TypeMask = 0xF000;
    private const int RegularFile = 0x8000;

    /// <summary>Whether a file is one of them. A file whose type cannot be read counts as one, and is left alone.</summary>
    public static bool IsAt(string path) => StatusOf(CurrentFolder, path, DoNotFollowLinks, TypeOnly, out var status) != 0 || (status.Mode & TypeMask) != RegularFile;

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int StatusOf(int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out FileStatus status);

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private readonly struct FileStatus
    {
        [FieldOffset(28)]
        private readonly ushort _mode;

        public int Mode => _mode;
    }
}
