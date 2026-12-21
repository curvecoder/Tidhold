namespace Tidhold.Server.Data;

/// <summary>Steps of a move. The first three keep the home read-only (ADR 0013).</summary>
internal enum HomeMoveState
{
    Queued = 0,
    Copying = 1,

    /// <summary>The home points at the target. The old folder is still to be set aside.</summary>
    Switched = 2,
    Done = 3,
    Failed = 4,
    Cancelled = 5,
}

/// <summary>A move of a user's home to another storage location, run by a background worker (ADR 0013).</summary>
internal sealed class HomeMove
{
    /// <summary>The last state in which the home is read-only and the move can still be followed.</summary>
    public const HomeMoveState LastActiveState = HomeMoveState.Switched;

    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public Guid SourceLocationId { get; init; }

    /// <summary>Folder of the home in the source location when the move was asked for.</summary>
    public required string SourceFolder { get; init; }

    public Guid TargetLocationId { get; init; }

    public HomeMoveState State { get; set; }

    public long BytesTotal { get; set; }

    public long BytesCopied { get; set; }

    /// <summary>What stopped the move, shown to the administrator.</summary>
    public string? Error { get; set; }

    /// <summary>Whether the old folder is still kept in the source location's <c>.moved</c> folder.</summary>
    public bool OldCopyKept { get; set; }

    public DateTimeOffset RequestedAt { get; init; }

    public DateTimeOffset? FinishedAt { get; set; }
}
