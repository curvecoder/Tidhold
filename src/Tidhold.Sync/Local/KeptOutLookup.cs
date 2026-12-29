using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// Answers <see cref="SyncFolder.IsKeptOut"/> for the many entries of a comparison. Asked in order, it looks at each folder
/// only once, and remembers only those above the last entry. It is good for one reading, while the choices of the user stay
/// the same.
/// </summary>
internal sealed class KeptOutLookup(SyncFolder folder)
{
    private readonly Stack<(string Path, bool IsFiltered)> _above = new();
    private readonly IReadOnlyList<ExclusionFilter> _filters = folder.Filters;

    /// <summary>Whether the user or the system keeps an entry out of the synchronisation.</summary>
    public bool Contains(string path, EntryKind kind) =>
        folder.IsExcluded(path) || IsFolderFiltered(SyncFolder.ParentOf(path)) || ExclusionFilter.AnyHere(_filters, path, kind);

    private bool IsFolderFiltered(string path)
    {
        if (path.Length == 0 || _filters.Count == 0)
        {
            return false;
        }

        while (_above.TryPeek(out var last) && !IsAtOrBelow(path, last.Path))
        {
            _above.Pop();
        }

        if (_above.TryPeek(out var known) && known.Path.Length == path.Length)
        {
            return known.IsFiltered;
        }

        var isFiltered = IsFolderFiltered(SyncFolder.ParentOf(path)) || ExclusionFilter.AnyHere(_filters, path, EntryKind.Folder);
        _above.Push((path, isFiltered));
        return isFiltered;
    }

    private static bool IsAtOrBelow(string path, string top) => path.StartsWith(top, StringComparison.Ordinal) && (path.Length == top.Length || path[top.Length] == '/');
}
