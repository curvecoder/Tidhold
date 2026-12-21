using Tidhold.Server.Storage;

namespace Tidhold.Server.Files;

/// <summary>Checks a folder an administrator proposes as a storage location.</summary>
internal static class StorageFolder
{
    // System folders on Linux: a location there would let users write into the system or read what it exposes.
    private static readonly string[] LinuxSystemFolders = ["/bin", "/boot", "/dev", "/etc", "/lib", "/lib64", "/proc", "/run", "/sbin", "/sys", "/usr"];

    /// <summary>Accepts an absolute path to an existing folder, and returns its full form.</summary>
    public static (string? Root, string? Error) Read(string? rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || !Path.IsPathFullyQualified(rootPath))
        {
            return (null, "The folder must be an absolute path on the server.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        return Directory.Exists(root)
            ? (root, null)
            : (null, $"The folder {root} does not exist, or the server cannot see it. In a container, mount the disk first.");
    }

    /// <summary>
    /// Names the reason a folder cannot hold user files: the root of a disk, a system folder, or a folder that overlaps the
    /// application, its web root or its data directory. Files there could be served without sign-in or damage the server.
    /// </summary>
    /// <returns>The reason, or null when the folder may be used.</returns>
    public static string? FindForbiddenOverlap(string root, IEnumerable<string> protectedFolders)
    {
        if (IsDiskRoot(root))
        {
            return "The root of a disk cannot be a storage location: choose a folder on it.";
        }

        if (!OperatingSystem.IsWindows() && Array.Exists(LinuxSystemFolders, folder => Overlaps(root, folder)))
        {
            return "A system folder cannot be a storage location.";
        }

        return protectedFolders.Any(folder => Overlaps(root, folder))
            ? "This folder contains or is inside the application, the data directory or another storage location."
            : null;
    }

    /// <summary>Proves the server can write in the folder.</summary>
    /// <returns>Null when it can, otherwise the reason.</returns>
    public static async Task<string?> ProbeAsync(string root, CancellationToken cancellationToken)
    {
        try
        {
            await DataDirectoryProbe.WriteAsync(root, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The administrator gets the reason in the answer. Nothing else depends on this folder yet.
            return $"The server cannot write in {root}: {exception.Message}";
        }
    }

    /// <summary>Whether one folder is the other or contains it.</summary>
    public static bool Overlaps(string first, string second)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var a = WithFinalSeparator(first);
        var b = WithFinalSeparator(second);
        return a.StartsWith(b, comparison) || b.StartsWith(a, comparison);
    }

    private static bool IsDiskRoot(string root) =>
        string.Equals(WithFinalSeparator(root), WithFinalSeparator(Path.GetPathRoot(root) ?? string.Empty), StringComparison.OrdinalIgnoreCase);

    // The root of a disk keeps its separator when trimmed ("/" or "C:\"). Others get one, so "/data" never matches "/data2".
    private static string WithFinalSeparator(string folder)
    {
        var full = Path.GetFullPath(folder);
        return Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
    }
}
