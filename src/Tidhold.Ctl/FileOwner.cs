using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Tidhold.Ctl;

/// <summary>
/// Gives a file root created the owner and mode of another one, on Linux: a database only root could open would keep the
/// server, which runs as its own account, from starting.
/// </summary>
internal static class FileOwner
{
    // Values and layout of statx(2), which are the same on every architecture, unlike those of stat(2).
    private const int CurrentFolder = -100;
    private const int NoFollow = 0x100;
    private const uint ModeAndOwner = 0x2 | 0x8 | 0x10;
    private const int ResultBytes = 256;
    private const int UserOffset = 20;
    private const int GroupOffset = 24;

    /// <summary>Copies the owner and group of <paramref name="model"/>, a file or a folder, to the open file.</summary>
    /// <exception cref="IOException">The owner could not be read or changed.</exception>
    public static void Copy(string model, SafeFileHandle file)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var result = new byte[ResultBytes];
        if (ReadStatus(CurrentFolder, model, NoFollow, ModeAndOwner, result) != 0)
        {
            throw new IOException($"The owner of {model} could not be read (error {Marshal.GetLastPInvokeError()}).");
        }

        if (ChangeOwner(file, BitConverter.ToUInt32(result, UserOffset), BitConverter.ToUInt32(result, GroupOffset)) != 0)
        {
            throw new IOException($"The restored file could not be given the owner of {model} (error {Marshal.GetLastPInvokeError()}).");
        }
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int ReadStatus(int folder, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, [Out] byte[] result);

    [DllImport("libc", EntryPoint = "fchown", SetLastError = true)]
    private static extern int ChangeOwner(SafeFileHandle file, uint user, uint group);
}
