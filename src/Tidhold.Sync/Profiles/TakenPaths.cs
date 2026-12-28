using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Profiles;

/// <summary>
/// What a link leaves to the others (ADR 0063). It is worked out from the links that exist, so that it never disagrees with
/// them.
/// </summary>
internal static class TakenPaths
{
    /// <summary>What every other link takes from one, told from its folder.</summary>
    /// <param name="name">Name of the link, or empty before it has one.</param>
    /// <param name="profile">The link.</param>
    /// <param name="links">All the links.</param>
    public static IReadOnlyList<string> Of(string name, SyncProfile profile, IEnumerable<(string Name, SyncProfile Profile)> links) =>
        [.. links.Where(link => !string.Equals(link.Name, name, StringComparison.Ordinal)).SelectMany(link => Of(name, profile, link.Profile)).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>What another link takes: its folder of Tidhold when it was added to this one, and its place on the computer.</summary>
    public static IEnumerable<string> Of(string name, SyncProfile profile, SyncProfile other)
    {
        // A folder of a share has the paths of that share: it takes nothing from the account's own files.
        var isAdded = name.Length > 0 && string.Equals(other.Main, name, StringComparison.Ordinal) && other.Share == profile.Share;
        var remote = isAdded ? RemotePaths.Of(other).Select(path => RemotePaths.Below(profile.RemoteFolder, path)).OfType<string>() : [];
        return remote.Concat(OnComputer(profile, other));
    }

    /// <summary>Tells whether another link of the same account synchronises an entry, told from the folder of one.</summary>
    /// <param name="name">Name of the link.</param>
    /// <param name="profile">The link.</param>
    /// <param name="links">All the links.</param>
    public static Func<string, EntryKind, bool> Rule(string name, SyncProfile profile, IReadOnlyCollection<(string Name, SyncProfile Profile)> links)
    {
        var taken = Of(name, profile, links);
        var others = links
            .Where(link => !string.Equals(link.Name, name, StringComparison.Ordinal) && link.Profile.HasFolder && link.Profile.Share == profile.Share
                && link.Profile.Server == profile.Server && string.Equals(link.Profile.UserName, profile.UserName, StringComparison.OrdinalIgnoreCase))
            .Select(link => (link.Profile, LeftToOthers: Of(link.Name, link.Profile, links))).ToList();
        return (path, kind) => SyncFolder.IsLeftOut(taken, path)
            || others.Exists(other => Synchronises(other.Profile, other.LeftToOthers, profile.RemoteFolder.Length == 0 ? path : $"{profile.RemoteFolder}/{path}", kind));
    }

    private static bool Synchronises(SyncProfile link, IReadOnlyList<string> leftToOthers, string remote, EntryKind kind)
    {
        if (string.Equals(remote, link.RemoteFolder, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return RemotePaths.Below(link.RemoteFolder, remote) is { } path
            && (link.Files.Count == 0 || link.Files.Contains(path, StringComparer.OrdinalIgnoreCase))
            && !SyncFolder.IsLeftOut(leftToOthers, path) && !LeftOutEntries.IsLeftOut(link, path, kind);
    }

    /// <summary>
    /// What the other links took from one before it changed, and no longer do. Its folder may still hold old copies of them,
    /// which must not be sent as new files.
    /// </summary>
    public static IEnumerable<string> Released(string name, SyncProfile before, SyncProfile wanted, IReadOnlyCollection<(string Name, SyncProfile Profile)> links) =>
        Of(name, before, links).Except(Of(name, wanted, links), StringComparer.OrdinalIgnoreCase);

    /// <summary>What another link takes because its folder is inside this one.</summary>
    public static IEnumerable<string> OnComputer(SyncProfile profile, SyncProfile other)
    {
        // Files followed alone are at the top of their folder: nothing below is about them.
        var relative = Path.GetRelativePath(profile.Folder, other.Folder);
        if (profile.Files.Count > 0 || relative is "." or ".." || Path.IsPathRooted(relative) || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return [];
        }

        var path = relative.Replace(Path.DirectorySeparatorChar, '/');
        return other.Files.Count == 0 ? [path] : other.Files.Select(file => $"{path}/{file}");
    }
}
