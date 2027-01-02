using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Rounds;

/// <summary>
/// Reads both sides for a comparison (ADR 0074). Most entries are the same on both, and nothing is ever done about them: they
/// are read one after the other and dropped. Only the rest is held in memory. Everything is held in the rare cases that need
/// it: when a folder the user's choices depend on was renamed, when a share to read only holds a name in another case, and
/// once the right to write is given.
/// </summary>
/// <param name="folder">The synchronised folder.</param>
/// <param name="names">Rules of the names.</param>
/// <param name="database">What is known of the server, and what both sides agreed on.</param>
/// <param name="mark">Gives the folder a new mark, once an accident was dealt with.</param>
internal sealed class SidesReader(SyncFolder folder, LocalNames names, SyncDatabase database, Action mark)
{
    /// <summary>Told what is left out from now on, because a folder above one that was has a new name.</summary>
    public Func<LeftOutChoices, CancellationToken, Task>? OnLeftOut { get; set; }

    /// <summary>Reads both sides.</summary>
    /// <param name="held">What the computer holds.</param>
    /// <param name="otherDisks">Folders where another disk is mounted.</param>
    /// <param name="isReadOnly">Whether the files can only be received.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public async Task<ComparedSides> ReadAsync(HeldFolders held, IReadOnlySet<string> otherDisks, bool isReadOnly, CancellationToken cancellationToken)
    {
        var isWhole = database.WasReadOnly && !isReadOnly;
        return (isWhole ? null : ReadDifferences(held, otherDisks, isReadOnly, cancellationToken)) ?? await ReadWholeAsync(held, otherDisks, isReadOnly, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads both sides and holds only what may matter, or returns null when everything does.</summary>
    /// <param name="held">What the computer holds.</param>
    /// <param name="otherDisks">Folders where another disk is mounted.</param>
    /// <param name="isReadOnly">Whether the files can only be received.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public ComparedSides? ReadDifferences(HeldFolders held, IReadOnlySet<string> otherDisks, bool isReadOnly, CancellationToken cancellationToken)
    {
        var isAfterAccident = IsAfterAccident();
        var found = new Differences(folder, names, DisksOf(otherDisks), isAfterAccident);
        var lookup = new SortedLookup(held);
        foreach (var (path, agreed, remote) in database.ReadBoth())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isSame = found.Add(path, lookup.Take(path), remote, agreed, lookup.IsInSameFolder(path));
            lookup.Note(path, isSame, agreed?.Kind == EntryKind.Folder);
        }

        foreach (var (path, entry) in lookup.TakeRest())
        {
            found.Add(path, entry, remote: null, agreed: null, isInSameFolder: false);
        }

        // The names of the files that are not followed count too, and were not kept. A link that follows some is small.
        if (isReadOnly && (folder.Files.Count > 0 || found.HoldsOtherCase()))
        {
            return null;
        }

        AddOtherCases(found, held);
        var marked = NameClashes.Mark(found.Local, found.Remote, found.Agreed, names);
        if (found.Known.Count > 0 && RenamedChoices.AreNeededBy(folder) && (found.MayHaveMovedIntoLeftOut() || new RenamedChoices(folder, found.Known).MayFind(found.Local, marked, found.LeftOut.Count > 0, found.LeavesOutAChoice)))
        {
            return null;
        }

        database.ForgetAgreedAt(found.Doubtful);
        if (isAfterAccident)
        {
            mark();
        }

        // Last: should the disk fail before, the next round still knows of the accident.
        database.NoteReadOnly(isReadOnly);
        database.EndAccident();
        var kept = Compare(found.Local, marked, found.Agreed, isReadOnly);
        return new ComparedSides(
            kept.Snapshot with { LeftOut = kept.Snapshot.LeftOut.Union(found.LeftOut, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal), PartlySame = lookup.PartlySame },
            [.. kept.Conflicts.Union(found.Conflicts, StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            found.AgreedEntries,
            found.AgreedFiles);
    }

    // A power cut, or a backup of the folder that was put back.
    private bool IsAfterAccident() => database.WasCutShort || !database.Knows(folder.ReadMark());

    // Of two names that differ by their case, only one has a place here. The one that is the same on both sides counts too.
    private void AddOtherCases(Differences found, HeldFolders held)
    {
        var wanted = found.FindOtherCases();
        if (wanted.Count == 0)
        {
            return;
        }

        var parents = wanted.Select(SyncFolder.ParentOf).ToHashSet(names.Comparer);
        foreach (var (path, entry) in held.Paths.Where(parents.Contains).SelectMany(parent => held.Read(parent) ?? new(StringComparer.Ordinal)))
        {
            if (wanted.Contains(path) && !found.Local.ContainsKey(path))
            {
                var (remote, agreed) = database.ReadEntry(path);
                found.KeepSame(path, entry, remote, agreed);
            }
        }
    }

    /// <summary>Reads both sides and holds everything.</summary>
    /// <param name="held">What the computer holds.</param>
    /// <param name="otherDisks">Folders where another disk is mounted.</param>
    /// <param name="isReadOnly">Whether the files can only be received.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public async Task<ComparedSides> ReadWholeAsync(HeldFolders held, IReadOnlySet<string> otherDisks, bool isReadOnly, CancellationToken cancellationToken)
    {
        var local = held.ToEntries();
        if (isReadOnly)
        {
            local = NameClashes.TakeNamesOf(database.ReadRemote().Keys, local, names);
        }

        // Read before a program cut short makes the round forget the folders that are gone: some may only have a new name.
        var paths = local.Keys.ToHashSet(StringComparer.Ordinal);
        var known = database.ReadAgreedVersions(local, paths);
        var agreed = ForgetDoubtful(known, local, paths, otherDisks, isReadOnly);
        var remote = NameClashes.Mark(local, FindFollowed(database.ReadRemoteVersions(agreed, paths)), agreed, names);
        await FollowRenamesAsync(local, remote, known, cancellationToken).ConfigureAwait(false);
        return Compare(local, remote, agreed, isReadOnly);
    }

    // What is missing here comes back when it may not be deleted there.
    private ComparedSides Compare(Dictionary<string, LocalEntry> local, Dictionary<string, RemoteEntry> remote, Dictionary<string, AgreedEntry> agreed, bool isReadOnly)
    {
        var leftOut = LeaveExcluded(local, remote);
        var conflicts = local.Where(entry => entry.Value.Kind == EntryKind.File && ConflictName.OriginalOf(entry.Key) is not null).Select(entry => entry.Key).Order(StringComparer.Ordinal).ToList();
        return new ComparedSides(
            new SyncSnapshot(local, remote, agreed, MayDeleteRemote: !isReadOnly) { LeftOut = leftOut }, conflicts, agreed.Count, agreed.Values.Count(entry => entry.Kind == EntryKind.File));
    }

    // The same as what cannot be read: nothing is done at or below it, and the folders above it stay.
    private HashSet<string> LeaveExcluded(Dictionary<string, LocalEntry> local, Dictionary<string, RemoteEntry> remote)
    {
        // A name may be a file on one side and a folder on the other: a filter that is about one of them leaves both alone.
        var keptOut = new KeptOutLookup(folder);
        var leftOut = local.Where(entry => keptOut.Contains(entry.Key, entry.Value.Kind)).Select(entry => entry.Key)
            .Concat(remote.Where(entry => keptOut.Contains(entry.Key, entry.Value.Kind)).Select(entry => entry.Key))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var path in leftOut)
        {
            local.Remove(path);
            remote.Remove(path);
        }

        // By the name each side gives them, which may differ from the user's choice by its case.
        foreach (var path in leftOut.Where(path => !keptOut.Contains(SyncFolder.ParentOf(path), EntryKind.Folder)))
        {
            local[path] = new LocalEntry(EntryKind.Unavailable);
        }

        return leftOut;
    }

    private async Task FollowRenamesAsync(Dictionary<string, LocalEntry> local, Dictionary<string, RemoteEntry> remote, IReadOnlyDictionary<string, AgreedEntry> known, CancellationToken cancellationToken)
    {
        if (known.Count == 0 || !RenamedChoices.AreNeededBy(folder) || new RenamedChoices(folder, known).Find(local, remote) is not { IsEmpty: false } more)
        {
            return;
        }

        // Kept before anything is done: a stop in the middle must not forget it.
        if (OnLeftOut is { } keep)
        {
            await keep(more, cancellationToken).ConfigureAwait(false);
        }

        (folder.Excluded, folder.Filters) = ([.. folder.Excluded, .. more.Paths], [.. folder.Filters, .. more.Filters]);
    }

    // What both sides agreed on, without what an accident on this computer makes doubtful.
    private Dictionary<string, AgreedEntry> ForgetDoubtful(Dictionary<string, AgreedEntry> agreed, Dictionary<string, LocalEntry> local, HashSet<string> paths, IReadOnlySet<string> otherDisks, bool isReadOnly)
    {
        if (IsAfterAccident())
        {
            database.KeepAgreedOnlyWhereHeld(local);
            mark();
            agreed = database.ReadAgreedVersions(local, paths);
        }

        // What was deleted here while the files could only be received was to come back. It is not to be deleted there once the
        // right to write is given.
        if (database.WasReadOnly && !isReadOnly)
        {
            var held = local.Keys.ToHashSet(names.Comparer);
            database.ForgetAgreed(path => !held.Contains(path));
            agreed = database.ReadAgreedVersions(local, paths);
        }

        database.NoteReadOnly(isReadOnly);

        // Taken back later, an excluded folder is compared as a new one. So is a file followed again after it was not. Once a
        // disk goes away, the place it is mounted on is an empty folder: its files must not look deleted.
        var keptOut = new KeptOutLookup(folder);
        var disks = DisksOf(otherDisks);
        var doubtful = agreed.Where(entry => keptOut.Contains(entry.Key, entry.Value.Kind) || !folder.IsFollowed(entry.Key) || (disks.Count > 0 && SyncRound.IsTold(entry.Key, disks)))
            .Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        database.ForgetAgreedAt(doubtful);
        return doubtful.Count == 0 ? agreed : agreed.Where(entry => !doubtful.Contains(entry.Key)).ToDictionary(StringComparer.Ordinal);
    }

    private HashSet<string> DisksOf(IReadOnlySet<string> otherDisks) =>
        otherDisks.Select(disk => Path.GetRelativePath(folder.Root, disk).Replace(Path.DirectorySeparatorChar, '/')).ToHashSet(StringComparer.Ordinal);

    private Dictionary<string, RemoteEntry> FindFollowed(Dictionary<string, RemoteEntry> remote) =>
        folder.Files.Count == 0 ? remote : remote.Where(entry => folder.IsFollowed(entry.Key)).ToDictionary(StringComparer.Ordinal);
}
