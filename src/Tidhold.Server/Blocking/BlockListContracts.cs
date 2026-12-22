namespace Tidhold.Server.Blocking;

/// <summary>A network an administrator wants to block.</summary>
/// <param name="Duration">How long the block lasts, and null blocks until the entry is removed.</param>
internal sealed record BlockNetworkRequest(string Network, string Reason, TimeSpan? Duration = null);

/// <summary>An entry of the block list as the administration shows it.</summary>
/// <param name="Automatic">True for a ban the server wrote after repeated sign-in lockouts (ADR 0039).</param>
/// <param name="Lockouts">Lockouts behind an automatic ban, null for an entry an administrator added.</param>
/// <param name="LockoutWindow">Time within which those lockouts happened, null for an entry an administrator added.</param>
internal sealed record BlockedNetworkSummary(
    Guid Id, string Network, string Reason, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, bool Automatic, int? Lockouts, TimeSpan? LockoutWindow);
