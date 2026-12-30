namespace Tidhold.Ctl.Backups;

/// <summary>
/// The lock file of a backup destination, which keeps a backup and a restore from using the same copies at once. Taking it
/// tells a destination that another run holds from one where nothing can be written, such as a disk mounted read-only.
/// </summary>
internal sealed class DestinationLock : IDisposable
{
    private readonly FileStream? _file;

    private DestinationLock(FileStream? file, string? busy, string? unwritable)
    {
        _file = file;
        Busy = busy;
        Unwritable = unwritable;
    }

    /// <summary>Why the lock is not held because another backup or restore holds it, or null.</summary>
    public string? Busy { get; }

    /// <summary>Why the lock is not held because the destination cannot be written, or null.</summary>
    public string? Unwritable { get; }

    /// <summary>Whether this run holds the lock.</summary>
    public bool Held => _file is not null;

    public static DestinationLock Take(string destination)
    {
        var path = Path.Combine(destination, BackupLayout.LockFile);
        try
        {
            return new DestinationLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), null, null);
        }
        catch (UnauthorizedAccessException exception)
        {
            return new DestinationLock(null, null, UnwritableReason(destination, exception.Message));
        }
        catch (IOException exception) when (IsHeldByAnother(exception))
        {
            return new DestinationLock(null, BusyReason(destination), null);
        }
        catch (IOException)
        {
            // Some file systems do not say why. A lock held by another run and a read-only disk both end here. Creating a new file tells them apart: only the
            // read-only disk refuses it.
            return ProbeWrite(destination) is { } refusal
                ? new DestinationLock(null, null, UnwritableReason(destination, refusal))
                : new DestinationLock(null, BusyReason(destination), null);
        }
    }

    public void Dispose() => _file?.Dispose();

    // ERROR_SHARING_VIOLATION on Windows, EWOULDBLOCK on Linux. Asked first: on a full disk, the new file of the probe is refused
    // too, and a restore would take the lock of a running backup for a read-only disk.
    private static bool IsHeldByAnother(IOException exception) => exception.HResult == (OperatingSystem.IsWindows() ? unchecked((int)0x80070020) : 11);

    private static string BusyReason(string destination) => $"Another backup or restore is using {destination}.";

    private static string UnwritableReason(string destination, string reason) =>
        $"Tidhold cannot write in {destination}: {reason} Is its disk mounted read-only, or may the tidhold account not write there?";

    private static string? ProbeWrite(string destination)
    {
        try
        {
            using var probe = new FileStream(Path.Combine(destination, $".write-test-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }
}
