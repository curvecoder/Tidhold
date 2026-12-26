using System.Runtime.InteropServices;

namespace Tidhold.Sync.Local;

/// <summary>
/// Recognises a folder of Windows where another disk is mounted. .NET tells of links, and may not count such a folder as one.
/// </summary>
internal static class WindowsVolumeMount
{
    // Length of \\?\Volume{GUID}\ with its end, the longest name there is.
    private const int NameLength = 50;

    public static bool IsAt(string folder) =>
        VolumeNameOf(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, new char[NameLength], NameLength);

    [DllImport("kernel32.dll", EntryPoint = "GetVolumeNameForVolumeMountPointW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VolumeNameOf(string folder, [Out] char[] name, int length);
}
