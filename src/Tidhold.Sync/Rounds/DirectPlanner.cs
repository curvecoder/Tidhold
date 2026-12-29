using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Rounds;

/// <summary>What can be done at once, and what cannot.</summary>
/// <param name="Operations">What to send, to receive or to note.</param>
/// <param name="Left">Paths to look at again: those held back, and those left to a comparison.</param>
/// <param name="NeedsComparison">Whether some of them need both sides compared whole.</param>
/// <param name="Later">When the first file held back may go, from now on, or null.</param>
/// <param name="Gone">Paths found gone from the computer before the system told of it.</param>
internal sealed record DirectPlan(IReadOnlyList<SyncOperation> Operations, IReadOnlyCollection<string> Left, bool NeedsComparison, TimeSpan? Later, IReadOnlyCollection<string> Gone);

/// <summary>
/// Finds what can be sent or received by looking only at the entries that changed (ADR 0073). Whatever is gone from one side
/// is left to a comparison of both, which tells a move from a deletion and counts the deletions. So is what both sides changed.
/// </summary>
internal sealed class DirectPlanner(SyncFolder folder, LocalNames names, LocalListing listing, SyncDatabase database, UploadRest rest, SyncSettings settings, TimeProvider clock)
{
    private enum Verdict
    {
        /// <summary>Nothing to do.</summary>
        Settled,

        /// <summary>Both sides know the entry, and one of them changed it.</summary>
        Changed,

        /// <summary>One side only has it, and it was never on the other. Or both have a folder that was never agreed on.</summary>
        Added,

        /// <summary>Only a comparison of both sides can tell.</summary>
        Unclear,
    }

    private sealed record Entry(string Path, LocalEntry? Local, RemoteEntry? Remote, AgreedEntry? Agreed);

    // What failed, as it was on both sides. Tried at each change of any other file, a large one that the server refuses would
    // keep the connection busy.
    private readonly Dictionary<string, (LocalEntry? Local, RemoteEntry? Remote)> _failed = new(StringComparer.Ordinal);

    /// <summary>Forgets what failed: a comparison tries it all again.</summary>
    public void ForgetFailures() => _failed.Clear();

    /// <summary>Notes what has just failed. Until it changes, only a comparison tries it again.</summary>
    /// <param name="paths">Paths of the problems.</param>
    public void NoteFailures(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            var entry = Read(path);
            _failed[path] = (entry.Local, entry.Remote);
        }
    }

    /// <summary>Whether an entry, or a folder above it, failed and did not change since.</summary>
    public bool IsStillFailed(string path)
    {
        for (var at = path; at.Length > 0 && _failed.Count > 0; at = SyncFolder.ParentOf(at))
        {
            if (_failed.TryGetValue(at, out var failed))
            {
                var entry = Read(at);
                return failed == (entry.Local, entry.Remote);
            }
        }

        return false;
    }

    /// <summary>Plans what the entries at some paths need.</summary>
    /// <param name="paths">Where something may have changed on either side since both agreed.</param>
    /// <param name="mayAct">False when files can only be received: everything that differs is left to the comparison.</param>
    /// <param name="locked">Folders where what was changed here is undone, which a comparison does.</param>
    /// <param name="isSomethingGone">Whether an entry gone from one side already waits for a comparison.</param>
    public DirectPlan Plan(IEnumerable<string> paths, bool mayAct, LockedFolders locked, bool isSomethingGone)
    {
        var found = paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(Read).Select(entry => (Entry: entry, Verdict: Judge(entry))).Where(entry => entry.Verdict != Verdict.Settled).ToList();
        var left = found.Where(entry => !mayAct || entry.Verdict == Verdict.Unclear || (entry.Verdict == Verdict.Changed && locked.Holds(entry.Entry.Path) && IsChangedHere(entry.Entry))).Select(entry => entry.Entry.Path).ToHashSet(StringComparer.Ordinal);
        var needsComparison = left.Count > 0;
        var gone = isSomethingGone || needsComparison ? [] : FindGone(found.Where(entry => entry.Verdict == Verdict.Added).Select(entry => entry.Entry));

        // Something new may be what is gone from another place. Sent as new, a file that was moved would lose its versions,
        // its shares and its links on the server.
        var isAddingHeld = isSomethingGone || needsComparison || gone.Count > 0;
        HashSet<string> added = isAddingHeld ? new(StringComparer.Ordinal) : FindAdded(found.Where(entry => entry.Verdict == Verdict.Added).Select(entry => entry.Entry));
        foreach (var path in found.Where(entry => entry.Verdict == Verdict.Added && !added.Contains(entry.Entry.Path)).Select(entry => entry.Entry.Path))
        {
            left.Add(path);
            needsComparison = true;
        }

        var ready = found.Select(entry => entry.Entry).Where(entry => !left.Contains(entry.Path)).ToList();
        TimeSpan? later = null;
        foreach (var entry in ready.Where(entry => WaitOf(entry) > TimeSpan.Zero).ToList())
        {
            var wait = WaitOf(entry);
            later = later is { } first && first < wait ? first : wait;
            left.Add(entry.Path);
            ready.Remove(entry);
        }

        return new DirectPlan(PlanOf(ready), left, needsComparison, later, gone);
    }

    // The system tells of the two halves of a move one after the other. A file that arrives with the size and the date of one
    // both sides knew, which is no longer there, is that one.
    private List<string> FindGone(IEnumerable<Entry> added)
    {
        var stamps = added.Where(entry => entry is { Remote: null, Local.Kind: EntryKind.File }).Select(entry => entry.Local?.Stamp ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        return stamps.Count == 0 ? [] : [.. database.FindAgreed(stamps).Where(path => !folder.Holds(path))];
    }

    private Entry Read(string path)
    {
        var (remote, agreed) = database.ReadEntry(path);
        return new Entry(path, listing.Find(path), remote, agreed);
    }

    private Verdict Judge(Entry entry)
    {
        if (!folder.IsFollowed(entry.Path) || IsLeftOut(entry))
        {
            // A choice made by its path follows the folders above it when they are renamed, which only a comparison finds out.
            return entry.Agreed is null && !(IsChosenByPath(entry.Path) && (entry.Local is null || entry.Remote is null)) ? Verdict.Settled : Verdict.Unclear;
        }

        var (local, remote, agreed) = (entry.Local?.Kind ?? EntryKind.Missing, entry.Remote?.Kind ?? EntryKind.Missing, entry.Agreed);
        return (local, remote) switch
        {
            // Forgotten here, the choices of the user could no longer follow a folder renamed on both sides. What is below a
            // folder that cannot be read looks missing too.
            (EntryKind.Missing, EntryKind.Missing) => agreed is null ? Verdict.Settled : Verdict.Unclear,
            _ when ConflictName.OriginalOf(entry.Path) is not null && !IsAgreedOn(entry) => Verdict.Unclear,
            (EntryKind.Folder, EntryKind.Folder) => agreed?.Kind == EntryKind.Folder ? Verdict.Settled : Verdict.Added,
            (EntryKind.File, EntryKind.File) => JudgeFiles(entry),
            (EntryKind.File or EntryKind.Folder, EntryKind.Missing) or (EntryKind.Missing, EntryKind.File or EntryKind.Folder) => agreed is null ? Verdict.Added : Verdict.Unclear,
            _ => Verdict.Unclear,
        };
    }

    private static bool IsChangedHere(Entry entry) => !string.Equals(entry.Local?.Stamp, entry.Agreed?.Stamp, StringComparison.Ordinal);

    private static bool IsAgreedOn(Entry entry) => entry is { Agreed: { Kind: EntryKind.File }, Local.Kind: EntryKind.File, Remote.Kind: EntryKind.File } && JudgeFiles(entry) == Verdict.Settled;

    private static Verdict JudgeFiles(Entry entry)
    {
        if (entry.Agreed is not { Kind: EntryKind.File } agreed)
        {
            return Verdict.Unclear;
        }

        return (string.Equals(entry.Local?.Stamp, agreed.Stamp, StringComparison.Ordinal), string.Equals(entry.Remote?.Tag, agreed.Tag, StringComparison.Ordinal)) switch
        {
            (true, true) => Verdict.Settled,
            (false, false) => Verdict.Unclear,
            _ => Verdict.Changed,
        };
    }

    // Of what is gone, nothing tells whether it was a file or a folder.
    private bool IsLeftOut(Entry entry) =>
        folder.IsKeptOut(SyncFolder.ParentOf(entry.Path), EntryKind.Folder)
        || (entry.Local is { } local && folder.IsKeptOut(entry.Path, local.Kind))
        || (entry.Remote is { } remote && folder.IsKeptOut(entry.Path, remote.Kind))
        || (entry.Local is null && entry.Remote is null && (folder.IsKeptOut(entry.Path, EntryKind.File) || folder.IsKeptOut(entry.Path, EntryKind.Folder)));

    private bool IsChosenByPath(string path)
    {
        if (folder.IsKeptOut(SyncFolder.ParentOf(path), EntryKind.Folder))
        {
            return false;
        }

        var chosen = folder.Filters.Where(filter => !filter.IsName).ToList();
        return folder.Excluded.Contains(path, StringComparer.OrdinalIgnoreCase) || ExclusionFilter.Any(chosen, path, EntryKind.File) || ExclusionFilter.Any(chosen, path, EntryKind.Folder);
    }

    // The new entries whose place is known on the side that receives them, and free there.
    private HashSet<string> FindAdded(IEnumerable<Entry> entries)
    {
        var sent = new HashSet<string>(StringComparer.Ordinal);
        var received = new HashSet<string>(StringComparer.Ordinal);
        var taken = new HashSet<string>(names.Comparer);
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var parent = SyncFolder.ParentOf(entry.Path);
            if (entry is { Local: not null, Remote: not null })
            {
                added.Add(entry.Path);
                continue;
            }

            var isSent = entry.Remote is null;
            var hasPlace = isSent
                ? parent.Length == 0 || sent.Contains(parent) || database.ReadEntry(parent).Remote?.Kind == EntryKind.Folder
                : (parent.Length == 0 || received.Contains(parent) || listing.Find(parent)?.Kind == EntryKind.Folder) && IsFree(entry.Path) && !taken.Contains(entry.Path);
            if (hasPlace)
            {
                (isSent ? sent : received).Add(entry.Path);
                taken.Add(entry.Path);
                added.Add(entry.Path);
            }
        }

        return added;
    }

    // Two names that differ only by case are one for Windows.
    private bool IsFree(string path) =>
        names.CanHold(path) && !Array.Exists(path.Split('/'), names.IsIgnored) && !listing.HoldsAnotherCaseOf(path, names.Comparer);

    // A file still being written, or sent a moment ago.
    private TimeSpan WaitOf(Entry entry)
    {
        if (entry.Local?.Kind != EntryKind.File || (entry.Agreed is { } agreed && string.Equals(agreed.Stamp, entry.Local.Stamp, StringComparison.Ordinal)))
        {
            return TimeSpan.Zero;
        }

        var age = clock.GetUtcNow().UtcDateTime - SyncFolder.DateOf(entry.Local.Stamp);
        var settling = age >= TimeSpan.Zero && age < settings.SettleTime ? settings.SettleTime - age : TimeSpan.Zero;
        var resting = rest.LeftFor(entry.Path);
        return settling > resting ? settling : resting;
    }

    // The same rules as a comparison, on these entries alone.
    private static IReadOnlyList<SyncOperation> PlanOf(IReadOnlyCollection<Entry> entries) =>
        SyncPlanner.Plan(new SyncSnapshot(MapOf(entries, entry => entry.Local), MapOf(entries, entry => entry.Remote), MapOf(entries, entry => entry.Agreed)));

    private static Dictionary<string, T> MapOf<T>(IReadOnlyCollection<Entry> entries, Func<Entry, T?> read)
        where T : class
    {
        var map = new Dictionary<string, T>(entries.Count, StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (read(entry) is { } held)
            {
                map[entry.Path] = held;
            }
        }

        return map;
    }
}
