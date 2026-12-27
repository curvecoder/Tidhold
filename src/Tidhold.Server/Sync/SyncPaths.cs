using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>Turns the paths of a home into those an app password sees.</summary>
internal static class SyncPaths
{
    // As the disk compares names.
    private static StringComparison Names => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// <paramref name="homePath"/> as seen by who was granted a space, or null when it tells them nothing. A change of the folder
    /// around a file shared on its own is one of that file, and those of its neighbours are not told (ADR 0066).
    /// </summary>
    public static string? SeenFrom(FileAccessGrant root, string homePath)
    {
        var path = BelowSpace(homePath, root.SpaceFolder);
        if (root.OnlyEntry is null || path is null)
        {
            return path;
        }

        return path.Length == 0 || string.Equals(path, root.OnlyEntry, Names) ? root.OnlyEntry : null;
    }

    /// <summary>
    /// <paramref name="homePath"/> as seen from the folder an app password is limited to, empty for that folder itself, or
    /// null when it lies outside.
    /// </summary>
    public static string? BelowSpace(string homePath, string spaceFolder)
    {
        if (spaceFolder.Length == 0)
        {
            return homePath;
        }

        // A change of a folder above, or of the whole home, may have changed this one too.
        if (homePath.Length == 0 || string.Equals(homePath, spaceFolder, Names) || spaceFolder.StartsWith(homePath + "/", Names))
        {
            return string.Empty;
        }

        return homePath.StartsWith(spaceFolder + "/", Names) ? homePath[(spaceFolder.Length + 1)..] : null;
    }
}
