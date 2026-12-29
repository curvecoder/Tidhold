namespace Tidhold.Sync.Planning;

/// <summary>
/// Protected files and folders whose name was only written in another case. On a disk that takes both for one name, the old one
/// can be neither downloaded nor compared as long as the new one stands there: it gets its name back first (ADR 0076).
/// </summary>
internal static class LockedNames
{
    /// <summary>The names to give back, the highest ones only. What they hold is looked at by the next round.</summary>
    /// <param name="snapshot">What is known of both sides.</param>
    /// <param name="comparer">How the disk compares two names.</param>
    public static IReadOnlyList<SyncOperation> Find(SyncSnapshot snapshot, StringComparer comparer)
    {
        if (snapshot.Locked.IsEmpty || !comparer.Equals("a", "A"))
        {
            return [];
        }

        var given = snapshot.Remote.Keys.Where(snapshot.Locked.Keeps).ToHashSet(comparer);
        var renamed = snapshot.Local
            .Where(entry => entry.Value.Kind is EntryKind.File or EntryKind.Folder && !snapshot.Remote.ContainsKey(entry.Key))
            .Select(entry => (entry.Key, entry.Value.Stamp, Name: given.TryGetValue(entry.Key, out var name) && !snapshot.Local.ContainsKey(name) ? name : string.Empty))
            .Where(entry => entry.Name.Length > 0)
            .OrderBy(entry => entry.Key.Length)
            .ToList();
        var tops = new List<SyncOperation>();
        foreach (var (path, stamp, name) in renamed.Where(entry => !tops.Exists(top => entry.Key.StartsWith(top.From + "/", StringComparison.Ordinal))))
        {
            tops.Add(new SyncOperation(SyncAction.MoveBack, name, stamp, From: path));
        }

        return tops;
    }
}
