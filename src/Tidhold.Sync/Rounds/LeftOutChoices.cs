using Tidhold.Sync.Local;

namespace Tidhold.Sync.Rounds;

/// <summary>What a round leaves out from now on, to be kept with the choices of the user.</summary>
/// <param name="Paths">Paths from the top of the folder.</param>
/// <param name="Filters">Patterns.</param>
internal sealed record LeftOutChoices(IReadOnlyList<string> Paths, IReadOnlyList<ExclusionFilter> Filters)
{
    public bool IsEmpty => Paths.Count + Filters.Count == 0;
}
