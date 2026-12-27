using System.Text;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Profiles;

/// <summary>Which part of the user's space each link is about (ADR 0061).</summary>
internal static class RemotePaths
{
    /// <summary>Reads a folder of Tidhold the user wrote, or returns null when it is not one. Empty is the top of the space.</summary>
    public static string? Read(string text, LocalNames names)
    {
        var path = string.Join('/', text.Replace('\\', '/').Split('/').Select(part => part.Trim()).Where(part => part.Length > 0)).Normalize(NormalizationForm.FormC);
        return path.Length == 0 || (names.CanHold(path) && !Array.Exists(path.Split('/'), names.IsIgnored)) ? path : null;
    }

    /// <summary>What a link has for itself: its folder, or the files it follows.</summary>
    public static IEnumerable<string> Of(SyncProfile profile) =>
        profile.Files.Count == 0 ? [profile.RemoteFolder] : profile.Files.Select(file => profile.RemoteFolder.Length == 0 ? file : $"{profile.RemoteFolder}/{file}");

    /// <summary>Whether two links would write the same files.</summary>
    public static bool Meet(SyncProfile one, SyncProfile other) => Of(one).Any(path => Of(other).Any(taken => IsAtOrBelow(path, taken) || IsAtOrBelow(taken, path)));

    /// <summary>Whether an added link would take the folder the main one goes with.</summary>
    public static bool Covers(SyncProfile added, SyncProfile main) => main.RemoteFolder.Length > 0 && Of(added).Any(path => IsAtOrBelow(main.RemoteFolder, path));

    /// <summary>A path of Tidhold told from one of its folders, or null when it is not below it.</summary>
    public static string? Below(string folder, string path)
    {
        if (folder.Length == 0)
        {
            return path;
        }

        return path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase) ? path[(folder.Length + 1)..] : null;
    }

    // Without regard to case: two folders that differ only by it cannot stand side by side on Windows.
    private static bool IsAtOrBelow(string path, string folder) =>
        folder.Length == 0 || string.Equals(path, folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);
}
