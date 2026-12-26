namespace Tidhold.Server.Sync;

/// <summary>Turns the paths of a home into those an app password sees.</summary>
internal static class SyncPaths
{
    // As the disk compares names.
    private static StringComparison Names => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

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
