using System.Runtime.InteropServices;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Hard links through link(2) of the C library. .NET makes symbolic links only, and a symbolic link to the previous copy
/// would break once rotation removes it, where a hard link keeps the file as long as one copy names it.
/// </summary>
internal sealed class LinuxFileLinker : IFileLinker
{
    public bool TryLink(string existing, string link) =>
        // On Windows, where only the tests run, each copy is a full copy.
        OperatingSystem.IsLinux() && Link(existing, link) == 0;

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string existing, [MarshalAs(UnmanagedType.LPUTF8Str)] string link);
}
