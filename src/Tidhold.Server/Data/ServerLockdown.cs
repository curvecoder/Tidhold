namespace Tidhold.Server.Data;

/// <summary>
/// The lockdown of the server, kept while it lasts (ADR 0040). There is at most one row: the server is in lockdown while it
/// exists, across restarts, until an administrator or tidholdctl lifts it.
/// </summary>
internal sealed class ServerLockdown
{
    /// <summary>The only key the table holds.</summary>
    public const int SingleId = 1;

    public int Id { get; init; } = SingleId;

    public DateTimeOffset StartedAt { get; init; }

    /// <summary>Who started it: tidholdctl, the only way in.</summary>
    public required string StartedBy { get; init; }
}
