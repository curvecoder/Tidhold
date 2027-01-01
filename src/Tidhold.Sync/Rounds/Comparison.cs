using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Rounds;

/// <summary>What a comparison of both sides leads to.</summary>
/// <param name="Plan">What is to be done.</param>
/// <param name="Problems">What is left as it is.</param>
/// <param name="Conflicts">Versions set aside.</param>
/// <param name="Ended">The result when the round stops there, or null when the plan is to be carried out.</param>
internal sealed record Comparison(IReadOnlyList<SyncOperation> Plan, List<SyncProblem> Problems, IReadOnlyList<string> Conflicts, SyncResult? Ended = null);
