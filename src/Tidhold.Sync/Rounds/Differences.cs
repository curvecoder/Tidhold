using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Rounds;

/// <summary>Keeps, of all the entries of both sides, those that something may have to be done about.</summary>
/// <param name="folder">The synchronised folder, with the choices of the user.</param>
/// <param name="names">Rules of the names.</param>
/// <param name="disks">Folders where another disk is mounted, from the top.</param>
/// <param name="isAfterAccident">
/// Whether what differs from what was agreed on may be the work of an accident, and not of the user: it is then forgotten.
/// </param>
internal sealed class Differences(SyncFolder folder, LocalNames names, HashSet<string> disks, bool isAfterAccident)
{
    private readonly KeptOutLookup _keptOut = new(folder);
    private readonly bool _choicesFollowRenames = RenamedChoices.AreNeededBy(folder);
    private readonly ChoiceNames _choices = new(folder);
    private readonly HashSet<int> _heldLeftOut = [];
    private (string Folder, bool IsRefused) _lastFolder = (string.Empty, false);

    public Dictionary<string, LocalEntry> Local { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, RemoteEntry> Remote { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, AgreedEntry> Agreed { get; } = new(StringComparer.Ordinal);

    /// <summary>What both sides agreed on, with what is about to be forgotten.</summary>
    public Dictionary<string, AgreedEntry> Known { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// What was agreed on and must be forgotten. Taken back later, an excluded folder is compared as a new one. So is a file
    /// followed again after it was not. Once a disk goes away, the place it is mounted on is an empty folder: its files must
    /// not look deleted.
    /// </summary>
    public HashSet<string> Doubtful { get; } = new(StringComparer.Ordinal);

    /// <summary>The highest folders the user left out, when they hold something.</summary>
    public HashSet<string> LeftOut { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether a folder that is left out holds an entry with the last name of a choice. It is not kept either.</summary>
    public bool LeavesOutAChoice { get; private set; }

    /// <summary>The conflicts among the entries that are the same on both sides.</summary>
    public List<string> Conflicts { get; } = [];

    public int AgreedEntries { get; private set; }

    public int AgreedFiles { get; private set; }

    /// <summary>Looks at one entry. Returns whether it is the same on both sides, and was not kept.</summary>
    /// <param name="path">Its path.</param>
    /// <param name="local">What the computer holds.</param>
    /// <param name="remote">What the server holds.</param>
    /// <param name="agreed">What both sides agreed on.</param>
    /// <param name="isInSameFolder">
    /// Whether all the folders above are the same on both sides. If not, one of them may be deleted, or have a new name: only
    /// all it holds tells what to do with it.
    /// </param>
    public bool Add(string path, LocalEntry? local, RemoteEntry? remote, AgreedEntry? agreed, bool isInSameFolder)
    {
        var known = agreed;
        var isFollowed = folder.IsFollowed(path);
        if (agreed is not null && (!isFollowed || (isAfterAccident && !IsHeld(local, agreed)) || _keptOut.Contains(path, agreed.Kind) || (disks.Count > 0 && SyncRound.IsTold(path, disks))))
        {
            Doubtful.Add(path);
            agreed = null;
        }

        AgreedEntries += agreed is null ? 0 : 1;
        AgreedFiles += agreed?.Kind == EntryKind.File ? 1 : 0;
        if (isInSameFolder && IsSame(local, remote, agreed) && !IsRefused(path))
        {
            if (agreed?.Kind == EntryKind.File && ConflictName.OriginalOf(path) is not null)
            {
                Conflicts.Add(path);
            }

            return true;
        }

        if (known is not null)
        {
            Known[path] = known;
        }

        // Below a folder that is left out, nothing is ever looked at: that folder stands for all it holds.
        if (IsBelowLeftOut(path, local, remote))
        {
            NoteLeftOut(path);
            LeavesOutAChoice |= _choicesFollowRenames && _choices.HasOneOf(path);
            NoteFile(path, local?.Kind, local?.Stamp);
            NoteFile(path, remote?.Kind, remote?.Tag);
            return false;
        }

        Keep(path, local, isFollowed ? remote : null, agreed);
        return false;
    }

    /// <summary>
    /// The names of the server that this computer may hold in another case. The entries that have them must be kept too, even
    /// when nothing is to be done about them.
    /// </summary>
    public HashSet<string> FindOtherCases() =>
        ReferenceEquals(names.Comparer, StringComparer.Ordinal) ? new(names.Comparer) : Remote.Keys.Where(path => !Local.ContainsKey(path)).ToHashSet(names.Comparer);

    /// <summary>Whether a name of the server that is missing here stands under another case.</summary>
    public bool HoldsOtherCase()
    {
        var others = FindOtherCases();
        return others.Count > 0 && Local.Keys.Any(path => !Remote.ContainsKey(path) && others.Contains(path));
    }

    private static bool IsHeld(LocalEntry? local, AgreedEntry agreed) => local?.Kind == agreed.Kind && string.Equals(local.Stamp, agreed.Stamp, StringComparison.Ordinal);

    private bool IsBelowLeftOut(string path, LocalEntry? local, RemoteEntry? remote) =>
        _keptOut.Contains(SyncFolder.ParentOf(path), EntryKind.Folder)
        && ((local is not null && _keptOut.Contains(path, local.Kind)) || (remote is not null && _keptOut.Contains(path, remote.Kind)));

    /// <summary>
    /// Whether a file one side no longer has under its name may stand in a folder that is left out. The files there are not
    /// held, only a number made of the version and the name of each, whatever its case. Two files may have the same: the answer is then true too
    /// often, never false.
    /// </summary>
    public bool MayHaveMovedIntoLeftOut() =>
        _heldLeftOut.Count > 0
        && Known.Any(entry => entry.Value.Kind == EntryKind.File && (_heldLeftOut.Contains(NumberOf(entry.Key, entry.Value.Stamp)) || _heldLeftOut.Contains(NumberOf(entry.Key, entry.Value.Tag))));

    private static int NumberOf(string path, string version) => HashCode.Combine(string.GetHashCode(path.AsSpan(path.LastIndexOf('/') + 1), StringComparison.OrdinalIgnoreCase), version);

    private void NoteFile(string path, EntryKind? kind, string? version)
    {
        if (_choicesFollowRenames && kind == EntryKind.File && version is not null)
        {
            _heldLeftOut.Add(NumberOf(path, version));
        }
    }

    // Neither side may tell of the folder itself, only of what is below: a journal that was read in part.
    private void NoteLeftOut(string path)
    {
        var top = SyncFolder.ParentOf(path);
        while (_keptOut.Contains(SyncFolder.ParentOf(top), EntryKind.Folder))
        {
            top = SyncFolder.ParentOf(top);
        }

        LeftOut.Add(top);
    }

    // Names the rules refuse are told to the user, even once agreed on: the rules may have changed.
    private bool IsRefused(string path)
    {
        var folderPath = SyncFolder.ParentOf(path);
        if (!string.Equals(folderPath, _lastFolder.Folder, StringComparison.Ordinal))
        {
            _lastFolder = (folderPath, folderPath.Length > 0 && folderPath.Split('/').Any(IsRefusedName));
        }

        return _lastFolder.IsRefused || IsRefusedName(path[(path.LastIndexOf('/') + 1)..]);
    }

    private bool IsRefusedName(string name) => !names.CanHold(name) || names.IsIgnored(name);
    /// <summary>Keeps an entry that is the same on both sides.</summary>
    public void KeepSame(string path, LocalEntry local, RemoteEntry? remote, AgreedEntry? agreed)
    {
        if (agreed is not null)
        {
            Known[path] = agreed;
        }

        Keep(path, local, remote, Doubtful.Contains(path) ? null : agreed);
    }

    private void Keep(string path, LocalEntry? local, RemoteEntry? remote, AgreedEntry? agreed)
    {
        if (local is not null)
        {
            Local[path] = local;
        }

        if (remote is not null)
        {
            Remote[path] = remote;
        }

        if (agreed is not null)
        {
            Agreed[path] = agreed;
        }
    }

    // Nothing to do, as the planner decides it for one entry.
    private static bool IsSame(LocalEntry? local, RemoteEntry? remote, AgreedEntry? agreed) =>
        agreed is { Kind: EntryKind.File or EntryKind.Folder } && local?.Kind == agreed.Kind && remote?.Kind == agreed.Kind
        && (agreed.Kind == EntryKind.Folder || (string.Equals(local.Stamp, agreed.Stamp, StringComparison.Ordinal) && string.Equals(remote.Tag, agreed.Tag, StringComparison.Ordinal)));
}
