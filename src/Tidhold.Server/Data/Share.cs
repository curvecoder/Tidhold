namespace Tidhold.Server.Data;

/// <summary>A folder, or a single file, of its owner's home that other accounts and groups may open (ADRs 0009 and 0066).</summary>
internal sealed class Share
{
    public Guid Id { get; init; }

    public Guid OwnerId { get; init; }

    /// <summary>What is shared, relative to the owner's home, names separated by "/", in composed form. Rewritten when it moves.</summary>
    public required string Path { get; set; }

    /// <summary>Whether a single file was shared. A folder that comes to its path later is not what was shared, and the reverse.</summary>
    public bool IsFile { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public List<ShareGrant> Grants { get; init; } = [];
}

/// <summary>What a grantee may do in a share. Each right includes the ones before it.</summary>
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
