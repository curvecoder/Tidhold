using Tidhold.Sync.Local;

namespace Tidhold.Sync.Profiles;

/// <summary>What the user changed in the filters of a link. A round may add some meanwhile, which a whole list would undo.</summary>
/// <param name="Added">Filters to add.</param>
/// <param name="Removed">Filters to remove.</param>
internal sealed record FilterChange(IReadOnlyList<ExclusionFilter> Added, IReadOnlyList<ExclusionFilter> Removed)
{
    public static readonly FilterChange None = new([], []);

    public bool IsNone => Added.Count + Removed.Count == 0;

    public IReadOnlyList<ExclusionFilter> Apply(IReadOnlyList<ExclusionFilter> known) => [.. known.Except(Removed).Union(Added)];
}
