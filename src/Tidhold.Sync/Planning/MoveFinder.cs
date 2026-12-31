namespace Tidhold.Sync.Planning;

/// <summary>
/// Recognises what was renamed or moved, on the computer or on the server. Sent as a move, it keeps its versions, its shares
/// and its links on the server. Received as one, it needs no download, and is not taken for a mass of deletions.
/// </summary>
internal static class MoveFinder
{
    /// <summary>
    /// Replaces a deletion and a creation by a move where the content is the same without doubt: one place only lost it, and
    /// one place only received it. Anything else stays as planned.
    /// </summary>
    public static IReadOnlyList<SyncOperation> Join(IReadOnlyList<SyncOperation> planned, SyncSnapshot snapshot)
    {
        List<SyncOperation> folders = [.. FindFolders(planned, snapshot, OnComputer(snapshot)), .. FindFolders(planned, snapshot, OnServer(snapshot))];
        var rest = planned.Where(operation => !folders.Exists(move => IsAtOrBelow(operation.Path, move.From) || IsAtOrBelow(operation.Path, move.Path))).ToList();
        List<SyncOperation> files = [.. FindFilesMovedHere(rest, snapshot), .. FindFilesMovedThere(rest, snapshot)];
        var moved = files.SelectMany(move => new[] { move.From, move.Path }).ToHashSet(StringComparer.Ordinal);
        return [.. rest.Where(operation => !moved.Contains(operation.Path)), .. folders, .. files];
    }

    /// <summary>One direction of a move: the side where someone renamed, and the side that follows.</summary>
    /// <param name="Delete">What the plan does to the old name on the side that follows.</param>
    /// <param name="Create">What it does to the new one.</param>
    /// <param name="Move">What replaces both.</param>
    /// <param name="Renamed">What the side where someone renamed holds, by its own versions.</param>
    /// <param name="RenamedVersion">The version of that side in what was agreed on.</param>
    /// <param name="Following">What the side that follows holds, by its own versions.</param>
    /// <param name="FollowingVersion">The version of that side in what was agreed on.</param>
    private sealed record Direction(
        SyncAction Delete,
        SyncAction Create,
        SyncAction Move,
        IEnumerable<Held> Renamed,
        Func<AgreedEntry, string> RenamedVersion,
        IEnumerable<Held> Following,
        Func<AgreedEntry, string> FollowingVersion);

    private sealed record Held(string Path, EntryKind Kind, string Version);

    private static Direction OnComputer(SyncSnapshot snapshot) =>
        new(SyncAction.DeleteRemote, SyncAction.CreateRemoteFolder, SyncAction.MoveRemote, HeldHere(snapshot), entry => entry.Stamp, HeldThere(snapshot), entry => entry.Tag);

    private static Direction OnServer(SyncSnapshot snapshot) =>
        new(SyncAction.DeleteLocal, SyncAction.CreateLocalFolder, SyncAction.MoveLocal, HeldThere(snapshot), entry => entry.Tag, HeldHere(snapshot), entry => entry.Stamp);

    private static IEnumerable<Held> HeldHere(SyncSnapshot snapshot) => snapshot.Local.Where(entry => !snapshot.LeftOut.Contains(entry.Key)).Select(entry => new Held(entry.Key, entry.Value.Kind, entry.Value.Stamp));

    private static IEnumerable<Held> HeldThere(SyncSnapshot snapshot) => snapshot.Remote.Select(entry => new Held(entry.Key, entry.Value.Kind, entry.Value.Tag));

    // The highest folder that is gone, with all it held, and a new folder that holds exactly the same.
    private static List<SyncOperation> FindFolders(IReadOnlyList<SyncOperation> planned, SyncSnapshot snapshot, Direction direction)
    {
        var deleted = planned.Where(operation => operation.Action == direction.Delete && snapshot.Agreed.GetValueOrDefault(operation.Path)?.Kind == EntryKind.Folder)
            .Select(operation => operation.Path).ToHashSet(StringComparer.Ordinal);
        var created = planned.Where(operation => operation.Action == direction.Create && !snapshot.Agreed.ContainsKey(operation.Path)).Select(operation => operation.Path).ToHashSet(StringComparer.Ordinal);
        if (deleted.Count == 0 || created.Count == 0)
        {
            return [];
        }

        var agreed = ContentsOf(deleted, snapshot.Agreed.Select(entry => new Held(entry.Key, entry.Value.Kind, direction.RenamedVersion(entry.Value))));
        var renamed = ContentsOf(created, direction.Renamed);

        // What was added, changed or deleted meanwhile on the side that follows is seen as a difference, and nothing is joined.
        var following = ContentsOf(deleted, direction.Following);
        var agreedThere = ContentsOf(deleted, snapshot.Agreed.Select(entry => new Held(entry.Key, entry.Value.Kind, direction.FollowingVersion(entry.Value))));
        var targets = renamed.ToLookup(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal);
        var sources = agreed.ToLookup(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal);
        var moves = new List<SyncOperation>();
        foreach (var from in deleted.Where(path => !deleted.Contains(ParentOf(path))).Order(StringComparer.Ordinal))
        {
            var content = agreed[from];
            if (HoldsAFile(content) && string.Equals(following[from], agreedThere[from], StringComparison.Ordinal) && sources[content].Count() == 1 && targets[content].Count() == 1)
            {
                moves.Add(new SyncOperation(direction.Move, targets[content].Single(), From: from));
            }
        }

        return moves;
    }

    // Renamed on the computer. The executor compares the content before it sends the move.
    private static IEnumerable<SyncOperation> FindFilesMovedHere(IReadOnlyList<SyncOperation> planned, SyncSnapshot snapshot)
    {
        var gone = planned.Where(operation => operation.Action == SyncAction.DeleteRemote && operation.Tag.Length > 0).ToLookup(operation => snapshot.Agreed[operation.Path].Stamp, StringComparer.Ordinal);
        var added = planned.Where(operation => operation is { Action: SyncAction.Upload, Tag.Length: 0 } && !snapshot.Agreed.ContainsKey(operation.Path)).ToLookup(operation => operation.Stamp, StringComparer.Ordinal);
        return Pair(gone, added).Select(pair => new SyncOperation(SyncAction.MoveRemote, pair.To.Path, pair.To.Stamp, pair.From.Tag, pair.From.Path));
    }

    // Moved to another folder on the server. The tag tells the date and the length only, and nothing compares the content
    // without a download: the file must have kept its name too.
    private static IEnumerable<SyncOperation> FindFilesMovedThere(IReadOnlyList<SyncOperation> planned, SyncSnapshot snapshot)
    {
        var gone = planned.Where(operation => operation.Action == SyncAction.DeleteLocal && operation.Stamp.Length > 0 && snapshot.Agreed.ContainsKey(operation.Path))
            .ToLookup(operation => $"{snapshot.Agreed[operation.Path].Tag}/{NameOf(operation.Path)}", StringComparer.Ordinal);
        var added = planned.Where(operation => operation is { Action: SyncAction.Download, Stamp.Length: 0 } && !snapshot.Agreed.ContainsKey(operation.Path))
            .ToLookup(operation => $"{operation.Tag}/{NameOf(operation.Path)}", StringComparer.Ordinal);
        return Pair(gone, added).Select(pair => new SyncOperation(SyncAction.MoveLocal, pair.To.Path, pair.From.Stamp, pair.To.Tag, pair.From.Path));
    }

    private static List<(SyncOperation From, SyncOperation To)> Pair(ILookup<string, SyncOperation> gone, ILookup<string, SyncOperation> added) =>
        [.. gone.Where(group => group.Count() == 1 && added[group.Key].Count() == 1).Select(group => (group.Single(), added[group.Key].Single()))];

    // Everything each folder holds, as one text: two folders with the same text hold the same.
    private static Dictionary<string, string> ContentsOf(HashSet<string> folders, IEnumerable<Held> entries)
    {
        var contents = folders.ToDictionary(path => path, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var (path, kind, version) in entries)
        {
            for (var parent = ParentOf(path); parent.Length > 0; parent = ParentOf(parent))
            {
                if (contents.TryGetValue(parent, out var held))
                {
                    held.Add($"{path[parent.Length..]}\n{kind}\n{version}\n");
                }
            }
        }

        return contents.ToDictionary(entry => entry.Key, entry => string.Concat(entry.Value.Order(StringComparer.Ordinal)), StringComparer.Ordinal);
    }

    // Two empty folders look the same without being it.
    private static bool HoldsAFile(string content) => content.Contains($"\n{EntryKind.File}\n", StringComparison.Ordinal);

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static string ParentOf(string path) => path.LastIndexOf('/') is > 0 and var end ? path[..end] : string.Empty;

    private static bool IsAtOrBelow(string path, string top) => string.Equals(path, top, StringComparison.Ordinal) || path.StartsWith(top + "/", StringComparison.Ordinal);
}
