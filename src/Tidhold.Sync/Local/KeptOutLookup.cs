using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Local;

/// <summary>
/// Answers <see cref="SyncFolder.IsKeptOut"/> for the many entries of a comparison, and looks at each folder only once. It
/// is good for one reading, while the choices of the user stay the same.
/// </summary>
internal sealed class KeptOutLookup(SyncFolder folder)
{
    private readonly Dictionary<string, bool> _folders = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<ExclusionFilter> _filters = folder.Filters;

    /// <summary>Whether the user or the system keeps an entry out of the synchronisation.</summary>
    public bool Contains(string path, EntryKind kind) =>
        folder.IsExcluded(path) || IsFolderFiltered(SyncFolder.ParentOf(path)) || ExclusionFilter.AnyHere(_filters, path, kind);

    private bool IsFolderFiltered(string path)
    {
        if (path.Length == 0)
        {
            return false;
        }

        if (!_folders.TryGetValue(path, out var isFiltered))
        {
            isFiltered = IsFolderFiltered(SyncFolder.ParentOf(path)) || ExclusionFilter.AnyHere(_filters, path, EntryKind.Folder);
            _folders[path] = isFiltered;
        }

        return isFiltered;
    }
}
