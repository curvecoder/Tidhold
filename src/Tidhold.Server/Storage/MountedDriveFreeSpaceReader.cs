namespace Tidhold.Server.Storage;

/// <summary>
/// Reads free space from the mount that holds the directory. On Linux a data disk is usually mounted below <c>/</c>,
/// so the drive is the mount point with the longest matching prefix, not the root of the path.
/// </summary>
internal sealed partial class MountedDriveFreeSpaceReader(ILogger<MountedDriveFreeSpaceReader> logger) : IFreeSpaceReader
{
    public long? GetAvailableBytes(string directory) => Read(directory, drive => drive.AvailableFreeSpace);

    public long? GetTotalBytes(string directory) => Read(directory, drive => drive.TotalSize);

    private long? Read(string directory, Func<DriveInfo, long> measure)
    {
        try
        {
            var fullPath = Path.GetFullPath(directory);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var drive = DriveInfo.GetDrives()
                .Where(candidate => candidate.IsReady && fullPath.StartsWith(candidate.RootDirectory.FullName, comparison))
                .MaxBy(candidate => candidate.RootDirectory.FullName.Length);

            return drive is null ? null : measure(drive);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Readiness reports Degraded when the value is unknown. The cause stays in the log for the administrator.
            LogFreeSpaceNotReadable(logger, directory, exception);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The free space of the disk holding {Directory} cannot be read")]
    private static partial void LogFreeSpaceNotReadable(ILogger logger, string directory, Exception exception);
}
