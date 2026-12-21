namespace Tidhold.Server.Blocking;

/// <summary>A network an administrator wants to block.</summary>
/// <param name="Duration">How long the block lasts, and null blocks until the entry is removed.</param>
internal sealed record BlockNetworkRequest(string Network, string Reason, TimeSpan? Duration = null);

internal sealed record BlockedNetworkSummary(Guid Id, string Network, string Reason, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt);
