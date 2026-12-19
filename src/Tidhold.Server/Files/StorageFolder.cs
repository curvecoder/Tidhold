using Tidhold.Server.Storage;

namespace Tidhold.Server.Files;

/// <summary>Checks a folder an administrator proposes as a storage location.</summary>
internal static class StorageFolder
{
    /// <summary>Accepts an absolute path to an existing folder the server can write to, and returns its full form.</summary>
    public static async Task<(string? Root, string? Error)> CheckAsync(string? rootPath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || !Path.IsPathFullyQualified(rootPath))
        {
            return (null, "The folder must be an absolute path on the server.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        if (!Directory.Exists(root))
        {
            return (null, $"The folder {root} does not exist, or the server cannot see it. In a container, mount the disk first.");
        }

        try
        {
            await DataDirectoryProbe.WriteAsync(root, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The administrator gets the reason in the answer; nothing else depends on this folder yet.
            return (null, $"The server cannot write in {root}: {exception.Message}");
        }

        return (root, null);
    }

    /// <summary>Whether one folder is the other or contains it.</summary>
    public static bool Overlaps(string first, string second)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var a = Path.TrimEndingDirectorySeparator(first) + Path.DirectorySeparatorChar;
        var b = Path.TrimEndingDirectorySeparator(second) + Path.DirectorySeparatorChar;
        return a.StartsWith(b, comparison) || b.StartsWith(a, comparison);
    }
}
