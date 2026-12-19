namespace Tidhold.Server.Files;

/// <summary>The location an administrator moves a user's home to.</summary>
/// <param name="LocationId">Target storage location.</param>
internal sealed record HomeMoveRequest(Guid? LocationId);

/// <summary>The move that was queued.</summary>
/// <param name="Id">Identifier of the move.</param>
internal sealed record HomeMoveCreated(Guid Id);

/// <summary>The latest moves, and how often a screen following a running move should read them again.</summary>
/// <param name="RefreshMilliseconds">Interval at which the progress of a running move is saved.</param>
/// <param name="Moves">The moves, newest first.</param>
internal sealed record HomeMoveList(long RefreshMilliseconds, IEnumerable<HomeMoveSummary> Moves);

/// <summary>A move as the administration lists it.</summary>
/// <param name="Id">Identifier of the move.</param>
/// <param name="UserId">User whose home moves.</param>
/// <param name="UserName">Name of that user.</param>
/// <param name="SourceLocation">Name of the location the home leaves.</param>
/// <param name="TargetLocation">Name of the location the home goes to.</param>
/// <param name="State">queued, copying, switched, done, failed or cancelled.</param>
/// <param name="BytesTotal">Size of the home, known once the copy starts.</param>
/// <param name="BytesCopied">Bytes written so far; files changed during the copy are counted again.</param>
/// <param name="Error">What stopped the move, or what is left to do by hand.</param>
/// <param name="OldCopyKept">Whether the old folder is still kept in the source location.</param>
/// <param name="RequestedAt">When the move was asked for.</param>
/// <param name="FinishedAt">When it ended.</param>
internal sealed record HomeMoveSummary(
    Guid Id,
    Guid UserId,
    string? UserName,
    string SourceLocation,
    string TargetLocation,
    string State,
    long BytesTotal,
    long BytesCopied,
    string? Error,
    bool OldCopyKept,
    DateTimeOffset RequestedAt,
    DateTimeOffset? FinishedAt);
