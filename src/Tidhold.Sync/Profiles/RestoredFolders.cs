namespace Tidhold.Sync.Profiles;

/// <summary>
/// The folders of a saved computer, and what each must keep out for the others (ADR 0082). On that computer, a link left to
/// the others what they took. Here, one of them may be missing, and its files would go with the link that holds its place.
/// </summary>
/// <param name="account">The account, without a folder.</param>
/// <param name="wanted">The folders to link.</param>
/// <param name="leftAside">Those the user does not want here.</param>
internal sealed class RestoredFolders(SyncProfile account, IReadOnlyList<SavedFolder> wanted, IReadOnlyList<SavedFolder> leftAside)
{
    private const string Main = "main";

    public IReadOnlyList<SavedFolder> Wanted => wanted;

    /// <summary>What a folder keeps out for the others, told from it.</summary>
    /// <param name="folder">One of the wanted folders.</param>
    /// <param name="linked">Those that have their own link by now, and need nothing more.</param>
    public IReadOnlyList<string> Kept(SavedFolder folder, IReadOnlyCollection<SavedFolder>? linked = null)
    {
        if (!IsUsable(folder.Folder))
        {
            return [];
        }

        var profile = ProfileOf(folder, folder);
        return [.. wanted.Concat(leftAside)
            .Where(other => !ReferenceEquals(other, folder) && linked?.Contains(other, ReferenceEqualityComparer.Instance) != true)
            .SelectMany(other => TakenPaths.Of(profile.Main.Length == 0 ? Main : string.Empty, profile, ProfileOf(other, folder)))
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    // A path of another system says nothing of a place here: only the folder of Tidhold counts then.
    private SyncProfile ProfileOf(SavedFolder folder, SavedFolder from) =>
        account with
        {
            Folder = IsUsable(folder.Folder) ? folder.Folder ?? string.Empty : from.Folder ?? string.Empty,
            RemoteFolder = folder.RemoteFolder ?? string.Empty,
            Files = folder.Files ?? [],
            Share = folder.Share,
            Main = folder.IsMain ? string.Empty : Main,
        };

    private static bool IsUsable(string? path) => path is { Length: > 0 } && !path.Contains('\0', StringComparison.Ordinal) && Path.IsPathFullyQualified(path);
}
