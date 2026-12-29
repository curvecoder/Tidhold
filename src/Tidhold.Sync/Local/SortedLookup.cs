using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// Finds the entries of the folder for paths asked in order, and tells those never asked. Each folder is unpacked once, and
/// only the folders above the last path are kept: what is below one follows it without a gap in the order of the database.
/// It also remembers, for these folders alone, which entries are the same on both sides.
/// </summary>
internal sealed class SortedLookup(HeldFolders held)
{
    private readonly Stack<OpenFolder> _open = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _partlySame = new(StringComparer.Ordinal);
    private readonly List<KeyValuePair<string, LocalEntry>> _rest = [];

    /// <summary>
    /// Folders with some entries that are the same on both sides, and others that are not. Good once the rest was taken.
    /// </summary>
    public IReadOnlySet<string> PartlySame => _partlySame;

    /// <summary>What the folder holds at a path, or null. The paths must come in the order of the database.</summary>
    public LocalEntry? Take(string path) => Open(SyncFolder.ParentOf(path)).Entries.Remove(path, out var entry) ? entry : null;

    /// <summary>Whether the folder of a path is the same on both sides, and all the folders above it.</summary>
    public bool IsInSameFolder(string path) => Open(SyncFolder.ParentOf(path)).IsSame;

    /// <summary>Notes whether the last path taken is the same on both sides.</summary>
    public void Note(string path, bool isSame, bool isFolder)
    {
        var parent = Open(SyncFolder.ParentOf(path));
        parent.HoldsSame |= isSame;
        parent.HoldsOther |= !isSame;
        if (isSame && isFolder)
        {
            parent.SameFolders.Add(path);
        }
    }

    /// <summary>The entries never asked, once all the paths were.</summary>
    public IEnumerable<KeyValuePair<string, LocalEntry>> TakeRest()
    {
        while (_open.Count > 0)
        {
            Close();
        }

        return _rest.Concat(held.Paths.Where(folder => !_seen.Contains(folder)).SelectMany(folder => held.Read(folder) ?? new(StringComparer.Ordinal)));
    }

    private OpenFolder Open(string folder)
    {
        while (_open.TryPeek(out var last) && !IsAtOrBelow(folder, last.Path))
        {
            Close();
        }

        var above = _open.TryPeek(out var found) ? found : null;
        if (above is not null && above.Path.Length == folder.Length)
        {
            return above;
        }

        _seen.Add(folder);
        var opened = new OpenFolder(folder, held.Read(folder) ?? new(StringComparer.Ordinal), folder.Length == 0 || above?.SameFolders.Contains(folder) == true);
        _open.Push(opened);
        return opened;
    }

    private void Close()
    {
        var folder = _open.Pop();
        _rest.AddRange(folder.Entries);
        if (folder is { HoldsSame: true, HoldsOther: true })
        {
            _partlySame.Add(folder.Path);
        }
    }

    private static bool IsAtOrBelow(string path, string top) =>
        top.Length == 0 || (path.StartsWith(top, StringComparison.Ordinal) && (path.Length == top.Length || path[top.Length] == '/'));

    /// <summary>A folder above the last path.</summary>
    /// <param name="path">Its path.</param>
    /// <param name="entries">What it holds and was not asked yet.</param>
    /// <param name="isSame">Whether it is the same on both sides, with all the folders above it.</param>
    private sealed class OpenFolder(string path, Dictionary<string, LocalEntry> entries, bool isSame)
    {
        public string Path { get; } = path;

        public Dictionary<string, LocalEntry> Entries { get; } = entries;

        public bool IsSame { get; } = isSame;

        public HashSet<string> SameFolders { get; } = new(StringComparer.Ordinal);

        public bool HoldsSame { get; set; }

        public bool HoldsOther { get; set; }
    }
}
