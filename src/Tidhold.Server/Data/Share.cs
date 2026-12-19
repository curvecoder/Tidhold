namespace Tidhold.Server.Data;

/// <summary>A folder of its owner's home that other accounts and groups may open (ADR 0009).</summary>
internal sealed class Share
{
    public Guid Id { get; init; }

    public Guid OwnerId { get; init; }

    /// <summary>Folder relative to the owner's home, names separated by "/", in composed form; rewritten when the folder moves.</summary>
    public required string Path { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public List<ShareGrant> Grants { get; init; } = [];
}

/// <summary>What a grantee may do in a share; each right includes the ones before it.</summary>
internal enum ShareRight
{
    Read = 1,
    Write = 2,
    Manage = 3,
}

/// <summary>A right on a share, given to exactly one user or one group.</summary>
internal sealed class ShareGrant
{
    public Guid Id { get; init; }

    public Guid ShareId { get; init; }

    public Guid? UserId { get; init; }

    public Guid? GroupId { get; init; }

    public ShareRight Right { get; set; }

    public DateTimeOffset CreatedAt { get; init; }
}
