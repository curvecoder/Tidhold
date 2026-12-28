using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Profiles;

/// <summary>A file that Tidhold still holds although it was just left out, or a folder with all it holds.</summary>
/// <param name="Path">Path from the top of the linked folder.</param>
/// <param name="IsFolder">Whether it is a folder.</param>
/// <param name="Files">The files that go with it, or itself, with their entity tags.</param>
internal sealed record LeftOutEntry(string Path, bool IsFolder, IReadOnlyDictionary<string, string> Files);

/// <summary>What Tidhold still holds of what the user just left out, to be offered to its trash (ADR 0069).</summary>
/// <param name="Entries">What to put in the trash, each folder once.</param>
/// <param name="Files">How many files that is.</param>
/// <param name="OnlyInTidhold">How many of them this computer does not have.</param>
internal sealed record LeftOutEntries(IReadOnlyList<LeftOutEntry> Entries, int Files, int OnlyInTidhold)
{
    public static readonly LeftOutEntries None = new([], 0, 0);

    /// <summary>The link they were found for.</summary>
    public SyncProfile? Link { get; init; }

    /// <summary>Whether a link still goes with the same folders.</summary>
    public bool IsAbout(SyncProfile profile) =>
        Link is { } link && link.Server == profile.Server && link.Share == profile.Share
        && string.Equals(link.Folder, profile.Folder, StringComparison.Ordinal) && string.Equals(link.RemoteFolder, profile.RemoteFolder, StringComparison.Ordinal);

    /// <summary>
    /// Looks for them. What was already left out before the change is not part of it, since the user may count on it there. Nor
    /// is what another link synchronises. A folder that holds any of that does not go as a whole.
    /// </summary>
    /// <param name="remote">What the server holds, as the last round saw it.</param>
    /// <param name="before">The link before the change.</param>
    /// <param name="after">The link now.</param>
    /// <param name="isTaken">Whether another link synchronises an entry.</param>
    /// <param name="isHere">Whether this computer has a file.</param>
    public static LeftOutEntries Find(IReadOnlyDictionary<string, RemoteEntry> remote, SyncProfile before, SyncProfile after, Func<string, EntryKind, bool> isTaken, Func<string, bool> isHere)
    {
        var concerned = remote.Where(entry => IsNew(entry.Key, entry.Value.Kind)).OrderBy(entry => entry.Key, StringComparer.Ordinal).ToList();
        var shared = FoldersAbove(concerned.Count == 0 ? [] : remote.Where(entry => !IsNew(entry.Key, entry.Value.Kind)).Select(entry => entry.Key));
        var wholes = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var onlyThere = 0;
        foreach (var (path, entry) in concerned)
        {
            var isFile = entry.Kind == EntryKind.File;
            var whole = Above(path).FirstOrDefault(wholes.ContainsKey);
            if (whole is null && !isFile && shared.Contains(path))
            {
                // What it holds is looked at one by one.
                continue;
            }

            whole ??= path;
            if (!wholes.TryGetValue(whole, out var files))
            {
                wholes[whole] = files = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            if (isFile)
            {
                files[path] = entry.Tag;
            }

            onlyThere += isFile && !isHere(path) ? 1 : 0;
        }

        return new LeftOutEntries([.. wholes.Select(entry => new LeftOutEntry(entry.Key, remote[entry.Key].Kind == EntryKind.Folder, entry.Value))], wholes.Values.Sum(files => files.Count), onlyThere) { Link = after };

        bool IsNew(string path, EntryKind kind) =>
            kind is EntryKind.File or EntryKind.Folder && IsLeftOut(after, path, kind) && !IsLeftOut(before, path, kind) && !isTaken(path, kind);
    }

    /// <summary>Whether a link leaves an entry out.</summary>
    public static bool IsLeftOut(SyncProfile profile, string path, EntryKind kind) => SyncFolder.IsLeftOut(profile.ExcludedFolders, path) || ExclusionFilter.Any(profile.Filters, path, kind);

    private static HashSet<string> FoldersAbove(IEnumerable<string> paths) => paths.SelectMany(Above).ToHashSet(StringComparer.OrdinalIgnoreCase);

    // The highest first.
    private static IEnumerable<string> Above(string path)
    {
        for (var end = path.IndexOf('/', StringComparison.Ordinal); end > 0; end = path.IndexOf('/', end + 1))
        {
            yield return path[..end];
        }
    }
}
