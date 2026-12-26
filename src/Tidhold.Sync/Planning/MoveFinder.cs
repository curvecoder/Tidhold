namespace Tidhold.Sync.Planning;

/// <summary>
/// Recognises what the user renamed or moved on the computer. Sent as a move, it keeps its versions, its shares and its links
/// on the server, which a deletion followed by an upload would destroy.
/// </summary>
internal static class MoveFinder
{
    /// <summary>
    /// Replaces a deletion and a creation by a move where the content is the same without doubt: one place only lost it, and
    /// one place only received it. Anything else stays as planned.
    /// </summary>
    public static IReadOnlyList<SyncOperation> Join(IReadOnlyList<SyncOperation> planned, SyncSnapshot snapshot)
    {
        var folders = FindFolders(planned, snapshot);
        var rest = planned.Where(operation => !folders.Exists(move => IsAtOrBelow(operation.Path, move.From) || IsAtOrBelow(operation.Path, move.Path))).ToList();
        var files = FindFiles(rest, snapshot);
        var moved = files.SelectMany(move => new[] { move.From, move.Path }).ToHashSet(StringComparer.Ordinal);
        return [.. rest.Where(operation => !moved.Contains(operation.Path)), .. folders, .. files];
    }

    // The highest folder that is gone, with all it held, and a new folder that holds exactly the same.
    private static List<SyncOperation> FindFolders(IReadOnlyList<SyncOperation> planned, SyncSnapshot snapshot)
    {
        var deleted = planned.Where(operation => operation.Action == SyncAction.DeleteRemote && operation.Tag.Length == 0).Select(operation => operation.Path).ToHashSet(StringComparer.Ordinal);
        var created = planned.Where(operation => operation.Action == SyncAction.CreateRemoteFolder && !snapshot.Agreed.ContainsKey(operation.Path)).Select(operation => operation.Path).ToHashSet(StringComparer.Ordinal);
        if (deleted.Count == 0 || created.Count == 0)
        {
            return [];
        }

        var agreed = ContentsOf(deleted, snapshot.Agreed.Select(entry => (entry.Key, entry.Value.Kind, entry.Value.Stamp)));
        var local = ContentsOf(created, snapshot.Local.Select(entry => (entry.Key, entry.Value.Kind, entry.Value.Stamp)));

        // What another computer added, changed or deleted there meanwhile is seen as a difference, and nothing is joined.
        var remote = ContentsOf(deleted, snapshot.Remote.Select(entry => (entry.Key, entry.Value.Kind, entry.Value.Tag)));
        var agreedTags = ContentsOf(deleted, snapshot.Agreed.Select(entry => (entry.Key, entry.Value.Kind, entry.Value.Tag)));
        var targets = local.ToLookup(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal);
        var sources = agreed.ToLookup(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal);
        var moves = new List<SyncOperation>();
        foreach (var from in deleted.Where(path => !deleted.Contains(ParentOf(path))).Order(StringComparer.Ordinal))
        {
            var content = agreed[from];
            if (HoldsAFile(content) && string.Equals(remote[from], agreedTags[from], StringComparison.Ordinal) && sources[content].Count() == 1 && targets[content].Count() == 1)
            {
                moves.Add(new SyncOperation(SyncAction.MoveRemote, targets[content].Single(), From: from));
            }
        }

        return moves;
    }

    private static List<SyncOperation> FindFiles(IReadOnlyList<SyncOperation> planned, SyncSnapshot snapshot)
    {
        var gone = planned.Where(operation => operation.Action == SyncAction.DeleteRemote && operation.Tag.Length > 0).ToLookup(operation => snapshot.Agreed[operation.Path].Stamp, StringComparer.Ordinal);
        var added = planned.Where(operation => operation is { Action: SyncAction.Upload, Tag.Length: 0 } && !snapshot.Agreed.ContainsKey(operation.Path)).ToLookup(operation => operation.Stamp, StringComparer.Ordinal);
        return
        [
            .. gone.Where(group => group.Count() == 1 && added[group.Key].Count() == 1)
                .Select(group => (From: group.Single(), To: added[group.Key].Single()))
                .Select(pair => new SyncOperation(SyncAction.MoveRemote, pair.To.Path, pair.To.Stamp, pair.From.Tag, pair.From.Path)),
        ];
    }

    // Everything each folder holds, as one text: two folders with the same text hold the same.
    private static Dictionary<string, string> ContentsOf(HashSet<string> folders, IEnumerable<(string Path, EntryKind Kind, string Version)> entries)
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

    private static string ParentOf(string path) => path.LastIndexOf('/') is > 0 and var end ? path[..end] : string.Empty;

    private static bool IsAtOrBelow(string path, string top) => string.Equals(path, top, StringComparison.Ordinal) || path.StartsWith(top + "/", StringComparison.Ordinal);
}
