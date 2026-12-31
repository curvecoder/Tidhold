namespace Tidhold.Sync.Planning;

/// <summary>
/// Turns the state of the computer, that of the server and what both agreed on last time into operations (ADR 0059). It reads
/// and writes nothing, so that every case can be tested. In doubt it keeps: a content known to one side only is never deleted.
/// </summary>
internal static class SyncPlanner
{
    private static readonly LocalEntry NothingLocal = new(EntryKind.Missing);
    private static readonly RemoteEntry NothingRemote = new(EntryKind.Missing);

    /// <summary>The operations of a round, in an order that can be run: folders before what they hold, deletions last, deepest first.</summary>
    public static IReadOnlyList<SyncOperation> Plan(SyncSnapshot snapshot)
    {
        var paths = new SortedSet<string>(StringComparer.Ordinal);
        paths.UnionWith(snapshot.Local.Keys);
        paths.UnionWith(snapshot.Remote.Keys);
        paths.UnionWith(snapshot.Agreed.Keys);

        var clashes = FindClashes(snapshot);
        var blocked = FindUnavailable(snapshot);
        blocked.UnionWith(FindHeldFolders(snapshot));
        var planned = paths
            .Where(path => !IsAtOrBelow(path, blocked) && !IsBelow(path, clashes))
            .Select(path => Decide(path, snapshot))
            .OfType<SyncOperation>()
            .ToList();
        var kept = Keep(MoveFinder.Join(KeepFoldersInUse(planned, snapshot, blocked), snapshot), snapshot.Locked);
        return
        [
            .. kept.Where(operation => !IsDeletion(operation)).OrderBy(operation => operation.Path, StringComparer.Ordinal),
            .. kept.Where(IsDeletion).OrderByDescending(operation => operation.Path.Count(letter => letter == '/')).ThenBy(operation => operation.Path, StringComparer.Ordinal),
        ];
    }

    /// <summary>Whether an operation removes an entry from one side.</summary>
    public static bool IsDeletion(SyncOperation operation) => operation.Action is SyncAction.DeleteLocal or SyncAction.DeleteRemote;

    /// <summary>Whether an operation undoes on the computer what was done to a protected entry.</summary>
    public static bool IsRestoring(SyncOperation operation) => operation.Action is SyncAction.Restore or SyncAction.MoveBack;

    // The server would refuse to change what a protected folder holds: the change made here is undone instead (ADR 0076). The
    // moves are known by then, and a folder renamed here gets its name back without a download.
    private static IReadOnlyList<SyncOperation> Keep(IReadOnlyList<SyncOperation> planned, LockedFolders locked) =>
        locked.IsEmpty ? planned : [.. planned.Select(operation => operation switch
        {
            { Action: SyncAction.Upload, Tag.Length: > 0 } when locked.Holds(operation.Path) => operation with { Action = SyncAction.Restore },
            { Action: SyncAction.DeleteRemote, Tag.Length: > 0 } when locked.Keeps(operation.Path) => operation with { Action = SyncAction.Restore },
            { Action: SyncAction.DeleteRemote } when locked.Keeps(operation.Path) => new SyncOperation(SyncAction.CreateLocalFolder, operation.Path),
            { Action: SyncAction.MoveRemote } when locked.Keeps(operation.From) => operation with { Action = SyncAction.MoveBack, Path = operation.From, From = operation.Path },
            _ => operation,
        })];

    /// <summary>
    /// The folders of the computer whose name a file of the server takes, while they hold something left out or that cannot be
    /// read. Under another name, what the user left out would no longer be recognised, and would be sent.
    /// </summary>
    public static IReadOnlyList<string> FindHeldFolders(SyncSnapshot snapshot)
    {
        var folders = FindClashes(snapshot).Where(path => snapshot.Local[path].Kind == EntryKind.Folder).ToHashSet(StringComparer.Ordinal);
        return folders.Count == 0 ? [] : [.. FindUnavailable(snapshot).Concat(snapshot.LeftOut).SelectMany(Parents).Where(folders.Contains).Distinct(StringComparer.Ordinal)];
    }

    // Nothing is known of what is at or below these paths.
    private static HashSet<string> FindUnavailable(SyncSnapshot snapshot)
    {
        var blocked = new HashSet<string>(StringComparer.Ordinal);
        blocked.UnionWith(snapshot.Local.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key));
        blocked.UnionWith(snapshot.Remote.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key));
        return blocked;
    }

    // A file on one side and a folder on the other. What the folder holds waits for the next round, once its name is settled.
    private static HashSet<string> FindClashes(SyncSnapshot snapshot) =>
        snapshot.Local
            .Where(entry => (entry.Value.Kind, snapshot.Remote.GetValueOrDefault(entry.Key, NothingRemote).Kind)
                is (EntryKind.File, EntryKind.Folder) or (EntryKind.Folder, EntryKind.File))
            .Select(entry => entry.Key)
            .ToHashSet(StringComparer.Ordinal);

    private static bool IsAtOrBelow(string path, HashSet<string> tops) => tops.Contains(path) || IsBelow(path, tops);

    private static bool IsBelow(string path, HashSet<string> tops) => tops.Count > 0 && Parents(path).Any(tops.Contains);

    private static IEnumerable<string> Parents(string path)
    {
        for (var end = path.LastIndexOf('/'); end > 0; end = path.LastIndexOf('/', end - 1))
        {
            yield return path[..end];
        }
    }

    private static SyncOperation? Decide(string path, SyncSnapshot snapshot)
    {
        var local = snapshot.Local.GetValueOrDefault(path, NothingLocal);
        var remote = snapshot.Remote.GetValueOrDefault(path, NothingRemote);
        var agreed = snapshot.Agreed.GetValueOrDefault(path);
        return (local.Kind, remote.Kind) switch
        {
            (EntryKind.Missing, EntryKind.Missing) => new SyncOperation(SyncAction.Forget, path),
            (EntryKind.Folder, EntryKind.Folder) => agreed?.Kind == EntryKind.Folder ? null : new SyncOperation(SyncAction.Agree, path),
            (EntryKind.File, EntryKind.File) when agreed is null && snapshot.IsServerRight => new SyncOperation(SyncAction.Reconcile, path, local.Stamp, remote.Tag) { IsServerRight = true },
            (EntryKind.File, EntryKind.File) => DecideFiles(path, local, remote, agreed),
            (not EntryKind.Missing, EntryKind.Missing) when agreed is null && snapshot.IsOnlyHereDeleted => new SyncOperation(SyncAction.DeleteLocal, path, local.Stamp),
            (EntryKind.Missing, _) => DecideLocalAbsence(path, remote, agreed, snapshot.MayDeleteRemote),
            (_, EntryKind.Missing) => DecideRemoteAbsence(path, local, agreed, snapshot.MayDeleteLocal),
            _ => new SyncOperation(SyncAction.SetLocalAside, path, local.Stamp, remote.Tag),
        };
    }

    private static SyncOperation? DecideFiles(string path, LocalEntry local, RemoteEntry remote, AgreedEntry? agreed)
    {
        var localChanged = agreed is not { Kind: EntryKind.File } || !Same(local.Stamp, agreed.Stamp);
        var remoteChanged = agreed is not { Kind: EntryKind.File } || !Same(remote.Tag, agreed.Tag);
        return (localChanged, remoteChanged) switch
        {
            (false, false) => null,
            (true, false) => new SyncOperation(SyncAction.Upload, path, local.Stamp, remote.Tag),
            (false, true) => new SyncOperation(SyncAction.Download, path, local.Stamp, remote.Tag),
            _ => new SyncOperation(SyncAction.Reconcile, path, local.Stamp, remote.Tag),
        };
    }

    // The computer has nothing. The server's entry goes only if it is the very one the computer had.
    private static SyncOperation DecideLocalAbsence(string path, RemoteEntry remote, AgreedEntry? agreed, bool mayDelete)
    {
        var isTheOneDeleted = mayDelete && agreed?.Kind == remote.Kind && (remote.Kind == EntryKind.Folder || Same(remote.Tag, agreed.Tag));
        if (isTheOneDeleted)
        {
            return new SyncOperation(SyncAction.DeleteRemote, path, Tag: remote.Tag);
        }

        return new SyncOperation(remote.Kind == EntryKind.Folder ? SyncAction.CreateLocalFolder : SyncAction.Download, path, Tag: remote.Tag);
    }

    // The server has nothing. The computer's entry goes only if it is the very one the server had.
    private static SyncOperation DecideRemoteAbsence(string path, LocalEntry local, AgreedEntry? agreed, bool mayDelete)
    {
        var isTheOneDeleted = mayDelete && agreed?.Kind == local.Kind && (local.Kind == EntryKind.Folder || Same(local.Stamp, agreed.Stamp));
        if (isTheOneDeleted)
        {
            return new SyncOperation(SyncAction.DeleteLocal, path, local.Stamp);
        }

        return new SyncOperation(local.Kind == EntryKind.Folder ? SyncAction.CreateRemoteFolder : SyncAction.Upload, path, local.Stamp);
    }

    // A folder deleted on one side stays when something below it is kept, is unknown, or has yet to be compared. It is then
    // made again on the side that lost it, before what it holds.
    private static IReadOnlyList<SyncOperation> KeepFoldersInUse(List<SyncOperation> planned, SyncSnapshot snapshot, HashSet<string> blocked)
    {
        var deleted = planned.Where(IsDeletion).Select(operation => operation.Path).ToHashSet(StringComparer.Ordinal);
        var inUse = snapshot.Local.Where(entry => entry.Value.Kind != EntryKind.Missing).Select(entry => entry.Key)
            .Concat(snapshot.Remote.Where(entry => entry.Value.Kind != EntryKind.Missing).Select(entry => entry.Key))
            .Where(path => !deleted.Contains(path))
            .Concat(blocked)
            .SelectMany(Parents)
            .ToHashSet(StringComparer.Ordinal);
        return
        [
            .. planned.Select(operation => operation switch
            {
                { Action: SyncAction.DeleteLocal } when inUse.Contains(operation.Path) => new SyncOperation(SyncAction.CreateRemoteFolder, operation.Path),
                { Action: SyncAction.DeleteRemote } when inUse.Contains(operation.Path) => new SyncOperation(SyncAction.CreateLocalFolder, operation.Path),
                _ => operation,
            }),
        ];
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);
}
