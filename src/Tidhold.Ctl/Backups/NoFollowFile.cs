using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Opens a file of the backup destination that root reads, which the service account can write (ADR 0050). A check of the
/// path followed by an opening would leave a moment to swap the file for a link or a named pipe, so on Linux the checks
/// are made on the open file: open(2) refuses a link and does not wait on a pipe, and only a seekable file of a bounded
/// size is kept.
/// </summary>
internal static class NoFollowFile
{
    // Flags of open(2) on Linux. O_NOFOLLOW differs between the architectures of the kernel.
    private const int ReadOnly = 0;
    private const int NonBlocking = 0x800;
    private const int CloseOnExec = 0x80000;
    private const int NoFollowOnX64 = 0x20000;
    private const int NoFollowOnArm = 0x8000;

    /// <summary>The file open for reading, or null when it is missing, a link, not a plain file, or longer than <paramref name="maximumBytes"/>.</summary>
    public static FileStream? OpenRegular(string path, long maximumBytes)
    {
        var handle = OperatingSystem.IsLinux() ? OpenOnLinux(path) : OpenElsewhere(path);
        if (handle is null)
        {
            return null;
        }

        var stream = new FileStream(handle, FileAccess.Read, bufferSize: 1);
        if (stream.CanSeek && stream.Length <= maximumBytes)
        {
            return stream;
        }

        // A pipe or a device cannot seek, and a file over the limit could fill the memory of root's process.
        stream.Dispose();
        return null;
    }

    /// <summary>
    /// The content of the file, or null when <see cref="OpenRegular"/> refuses it or when it grows past
    /// <paramref name="maximumBytes"/> while it is read: the account that writes it may still be writing.
    /// </summary>
    public static byte[]? ReadRegular(string path, long maximumBytes)
    {
        using var stream = OpenRegular(path, maximumBytes);
        if (stream is null)
        {
            return null;
        }

        var content = new byte[maximumBytes + 1];
        var length = 0;
        int read;
        while (length < content.Length && (read = stream.Read(content, length, content.Length - length)) > 0)
        {
            length += read;
        }

        return length > maximumBytes ? null : content[..length];
    }

    private static SafeFileHandle? OpenOnLinux(string path)
    {
        var noFollow = RuntimeInformation.ProcessArchitecture is Architecture.Arm64 or Architecture.Arm ? NoFollowOnArm : NoFollowOnX64;
        var descriptor = Open(path, ReadOnly | NonBlocking | CloseOnExec | noFollow);
        return descriptor < 0 ? null : new SafeFileHandle(descriptor, ownsHandle: true);
    }

    // Windows runs the tests only: no other account writes the folders they read, so a check of the path is enough there.
    private static SafeFileHandle? OpenElsewhere(string path)
    {
        var file = new FileInfo(path);
        return file.Exists && file.LinkTarget is null ? File.OpenHandle(path) : null;
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}
