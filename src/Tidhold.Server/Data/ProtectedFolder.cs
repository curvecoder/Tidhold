namespace Tidhold.Server.Data;

/// <summary>A folder of a home whose files the server does not let anyone change (ADR 0076).</summary>
internal sealed class ProtectedFolder
{
    public Guid Id { get; set; }

    public Guid OwnerId { get; set; }

    /// <summary>Path of the folder relative to the owner's home, with '/' separators.</summary>
    public string Path { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Until when its owner may change what it holds, or null while it is locked. A time that is over counts as null.</summary>
    public DateTimeOffset? UnlockedUntil { get; set; }

    public bool IsLockedAt(DateTimeOffset now) => UnlockedUntil is not { } until || until <= now;
}
