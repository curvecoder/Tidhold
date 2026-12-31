using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>One linked folder as the pages see it.</summary>
internal interface ISyncLink
{
    string Name { get; }

    SyncProfile Profile { get; }

    /// <summary>What the round under way or the last one told. Null while paused, or when the link could not be opened.</summary>
    SyncStatus? Status { get; }

    /// <summary>What the last finished round told. It stays while the next one runs.</summary>
    SyncStatus? Settled { get; }

    /// <summary>Why the link could not be opened, or null.</summary>
    LinkProblem? Problem { get; }

    /// <summary>An unexpected end of the synchronisation, or null.</summary>
    string? Failure { get; }

    bool IsPaused { get; }

    /// <summary>The last changes, the newest first.</summary>
    IReadOnlyList<SyncChange> Changes { get; }

    /// <summary>What other computers leave out of the same folder, and this one does not (ADR 0080).</summary>
    IReadOnlyList<ComputerChoices> Offers { get; }

    /// <summary>When the synchronisation goes on, if the server asked it to wait. Null otherwise.</summary>
    DateTimeOffset? WaitsUntil { get; }

    /// <summary>The user's answer about deletions, from the click until a round is done with it. Null otherwise.</summary>
    DeletionAnswer? Answering { get; }

    /// <summary>How far the round is, or null when no file moves.</summary>
    SyncProgress? ReadProgress();

    /// <summary>How far the deletions of the round are, or null when it has none.</summary>
    DeletionProgress? ReadDeletions();
}
