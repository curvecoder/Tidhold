namespace Tidhold.Server.Data;

/// <summary>A named set of accounts that files can be shared with (ADR 0006: groups are their own table, not Identity roles).</summary>
internal sealed class UserGroup
{
    public Guid Id { get; init; }

    public required string Name { get; set; }

    /// <summary>Upper-case form of <see cref="Name"/>, unique, so two groups cannot differ by case only.</summary>
    public required string NormalizedName { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    public List<UserGroupMember> Members { get; init; } = [];
}

/// <summary>Membership of an account in a group.</summary>
internal sealed class UserGroupMember
{
    public Guid GroupId { get; init; }

    public Guid UserId { get; init; }
}
