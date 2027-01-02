using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Rounds;

/// <summary>
/// Follows what the user left out once a folder above it has another name. A choice is a path, or a pattern of one: without
/// this, what it leaves out would be sent or downloaded as new.
/// </summary>
/// <param name="folder">The synchronised folder, with the choices.</param>
/// <param name="agreed">What both sides held at the end of the last round, before anything was forgotten.</param>
internal sealed class RenamedChoices(SyncFolder folder, IReadOnlyDictionary<string, AgreedEntry> agreed)
{
    private readonly HashSet<string> _agreedNames = agreed.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a choice of the folder depends on the names above it.</summary>
    public static bool AreNeededBy(SyncFolder folder) => folder.Excluded.Any(path => path.Contains('/', StringComparison.Ordinal)) || !folder.Filters.All(filter => filter.IsName);

    /// <summary>
    /// Whether <see cref="Find"/> may find something. The entries that are the same on both sides may be missing here: they
    /// can only make the answer true too often, never false. A folder that is gone for good must not make it true, or moving
    /// files to another disk would bring the whole list in memory.
    /// </summary>
    /// <param name="local">What the computer holds.</param>
    /// <param name="remote">What the server holds.</param>
    /// <param name="leavesOut">Whether entries of folders that are left out are missing here too.</param>
    /// <param name="leavesOutAChoice">Whether one of these has the last name of a choice.</param>
    public bool MayFind(IReadOnlyDictionary<string, LocalEntry> local, IReadOnlyDictionary<string, RemoteEntry> remote, bool leavesOut, bool leavesOutAChoice)
    {
        var sides = ReadSides(local, remote);
        var names = new ChoiceNames(folder);
        return Array.Exists(sides, side => side.Renamed.Any(HoldsAChoice) || (side.LostAFolder && (leavesOutAChoice || side.Entries.Any(entry => names.HasOneOf(entry.Path)))))
            || MayStandUnread(sides[0], leavesOut);
    }

    private bool HoldsAChoice((string From, string To) renamed) =>
        folder.Excluded.Any(path => path.StartsWith(renamed.From + "/", StringComparison.OrdinalIgnoreCase)) || folder.Filters.Any(filter => !filter.IsName && filter.Under(renamed.From, renamed.To) is not null);

    // What FollowUnread looks for: a new folder, where the disk may hold what the user left out of one that is gone.
    private bool MayStandUnread(Side computer, bool leavesOut) =>
        computer.LostAFolder
        && (leavesOut || computer.Entries.Any(entry => entry.Kind == EntryKind.Folder && !agreed.ContainsKey(entry.Path)))
        && agreed.Any(entry => !computer.Names.Contains(entry.Key) && folder.Excluded.Any(path => path.StartsWith(entry.Key + "/", StringComparison.OrdinalIgnoreCase)));

    private Side[] ReadSides(IReadOnlyDictionary<string, LocalEntry> local, IReadOnlyDictionary<string, RemoteEntry> remote) =>
    [
        Read(local.Select(entry => (entry.Key, entry.Value.Kind, entry.Value.Stamp)), entry => entry.Stamp),
        Read(remote.Select(entry => (entry.Key, entry.Value.Kind, entry.Value.Tag)), entry => entry.Tag),
    ];

    /// <summary>What to leave out from now on.</summary>
    public LeftOutChoices Find(IReadOnlyDictionary<string, LocalEntry> local, IReadOnlyDictionary<string, RemoteEntry> remote)
    {
        var sides = ReadSides(local, remote);
        var filters = folder.Filters.Where(filter => !filter.IsName).SelectMany(filter => sides.SelectMany(side => Follow(filter, side))).Distinct().Except(folder.Filters).ToList();
        var paths = folder.Excluded.SelectMany(path => sides.SelectMany(side => Follow(path, side)).Concat(FollowUnread(path, sides[0])))
            .Where(path => !folder.IsExcluded(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new LeftOutChoices(paths, filters);
    }

    /// <summary>One side.</summary>
    /// <param name="Entries">What it holds.</param>
    /// <param name="Names">The same names, without regard to case.</param>
    /// <param name="Renamed">Folders that moved, told by the files they hold.</param>
    /// <param name="LostAFolder">Whether a folder both sides had is no longer there under its name.</param>
    private sealed record Side(IReadOnlyList<(string Path, EntryKind Kind)> Entries, HashSet<string> Names, IReadOnlyList<(string From, string To)> Renamed, bool LostAFolder);

    private Side Read(IEnumerable<(string Path, EntryKind Kind, string Version)> held, Func<AgreedEntry, string> versionOf)
    {
        var entries = held.ToList();
        var names = entries.Select(entry => entry.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = entries.Where(entry => entry.Kind == EntryKind.File).ToDictionary(entry => entry.Path, entry => entry.Version, StringComparer.Ordinal);
        var known = agreed.Where(entry => entry.Value.Kind == EntryKind.File).ToDictionary(entry => entry.Key, entry => versionOf(entry.Value), StringComparer.Ordinal);
        return new Side(
            [.. entries.Select(entry => (entry.Path, entry.Kind))], names, RenamedFolders.Find(files, known), agreed.Any(entry => entry.Value.Kind == EntryKind.Folder && !names.Contains(entry.Key)));
    }

    private IEnumerable<ExclusionFilter> Follow(ExclusionFilter filter, Side side) =>
        side.Renamed.Select(pair => filter.Under(pair.From, pair.To)).OfType<ExclusionFilter>().Concat(side.LostAFolder ? filter.FollowRenames(side.Entries, side.Names, agreed) : []);

    private IEnumerable<string> Follow(string leftOut, Side side)
    {
        var told = side.Renamed.Where(pair => leftOut.StartsWith(pair.From + "/", StringComparison.OrdinalIgnoreCase)).Select(pair => (pair.To + leftOut[pair.From.Length..]).TrimStart('/'));
        if (FindGone(leftOut, side) is not { Length: > 0 } gone)
        {
            return told;
        }

        // The folder may have held no file to tell it by.
        var below = leftOut[gone.Length..];
        return told.Concat(side.Names.Where(path => path.Length > below.Length && path.EndsWith(below, StringComparison.OrdinalIgnoreCase) && !agreed.ContainsKey(path[..^below.Length])));
    }

    // Inside a folder that a filter leaves out, the computer is not read: only the disk tells that the path is there.
    private IEnumerable<string> FollowUnread(string leftOut, Side computer) =>
        FindGone(leftOut, computer) is { Length: > 0 } gone
            ? computer.Entries.Where(entry => entry.Kind == EntryKind.Folder && !agreed.ContainsKey(entry.Path)).Select(entry => entry.Path + leftOut[gone.Length..])
                .Where(path => ExclusionFilter.Any(folder.Filters, path, EntryKind.Unavailable) && folder.Holds(path))
            : [];

    // The highest folder above a path that both sides had, and that this one no longer has, or empty.
    private string FindGone(string leftOut, Side side)
    {
        var gone = string.Empty;
        for (var end = side.LostAFolder ? leftOut.LastIndexOf('/') : -1; end > 0; end = leftOut.LastIndexOf('/', end - 1))
        {
            gone = side.Names.Contains(leftOut[..end]) ? gone : leftOut[..end];
        }

        return _agreedNames.Contains(gone) ? gone : string.Empty;
    }
}
