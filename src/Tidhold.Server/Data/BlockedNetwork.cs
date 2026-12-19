namespace Tidhold.Server.Data;

/// <summary>A network an administrator refused; its requests are answered 403 before any other processing (ADR 0006).</summary>
internal sealed class BlockedNetwork
{
    public Guid Id { get; init; }

    /// <summary>Network in CIDR form; a single address is stored with its full prefix.</summary>
    public required string Network { get; init; }

    public string Reason { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>End of the block, or null for a block that lasts until removed.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }
}
