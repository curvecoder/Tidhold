using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Design;

/// <summary>A linked folder that never changes.</summary>
internal sealed record SampleLink(string Name, SyncProfile Profile, SyncStatus? Status) : ISyncLink
{
    public SyncStatus? Status { get; set; } = Status;

    public SyncProfile Profile { get; set; } = Profile;

    public SyncStatus? Settled { get => field ?? (Status?.State == SyncState.Working ? null : Status); init; }

    public LinkProblem? Problem { get; init; }

    public string? Failure => null;

    public bool IsPaused { get; init; }

    public IReadOnlyList<SyncChange> Changes { get; init; } = [];

    public IReadOnlyList<ComputerChoices> Offers { get; init; } = [];

    public DateTimeOffset? WaitsUntil { get; init; }

    public SyncProgress? Progress { get; set; }

    public DeletionAnswer? Answering { get; init; }

    public DeletionProgress? Deletions { get; init; }

    public SyncProgress? ReadProgress() => Progress;

    public DeletionProgress? ReadDeletions() => Deletions;
}
