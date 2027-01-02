using Tidhold.Sync.Local;

namespace Tidhold.Sync.Rounds;

/// <summary>
/// The last name of each choice of the user that is a path. Once a folder above such a choice has another name, what it left
/// out is found under the same last name, and nowhere else.
/// </summary>
/// <param name="folder">The synchronised folder, with the choices.</param>
internal sealed class ChoiceNames(SyncFolder folder)
{
    private readonly HashSet<string> _paths = folder.Excluded.Where(path => path.Contains('/', StringComparison.Ordinal)).Select(NameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private readonly List<ExclusionFilter> _filters = [.. folder.Filters.Where(filter => !filter.IsName)];

    /// <summary>Whether an entry has the last name of a choice.</summary>
    public bool HasOneOf(string path)
    {
        var name = NameOf(path);
        return _paths.Contains(name) || _filters.Exists(filter => filter.EndsLike(name));
    }

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];
}
