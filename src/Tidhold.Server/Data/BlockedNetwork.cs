namespace Tidhold.Server.Data;

/// <summary>A network an administrator refused, or the server banned. Its requests are answered 403 before any other processing (ADR 0006).</summary>
internal sealed class BlockedNetwork
{
    public Guid Id { get; init; }

    /// <summary>Network in CIDR form. A single address is stored with its full prefix.</summary>
    public required string Network { get; init; }

    public string Reason { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>End of the block, or null for a block that lasts until removed.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>True for a ban the server wrote after repeated sign-in lockouts of the address (ADR 0039).</summary>
    public bool IsAutomatic { get; init; }

    /// <summary>Lockouts that led to an automatic ban, or null for an entry an administrator added.</summary>
    public int? Lockouts { get; init; }

    /// <summary>Time within which those lockouts happened, or null for an entry an administrator added.</summary>
    public TimeSpan? LockoutWindow { get; init; }
}
