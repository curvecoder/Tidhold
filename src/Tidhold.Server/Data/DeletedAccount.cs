namespace Tidhold.Server.Data;

/// <summary>
/// An account an administrator deleted, whose files wait under <c>deleted/&lt;Id&gt;</c> of the storage locations until an
/// administrator removes them (ADR 0020).
/// </summary>
internal sealed class DeletedAccount
{
    public Guid Id { get; init; }

    /// <summary>Id the account had. The folders of the locations were named after it.</summary>
    public Guid UserId { get; init; }

    public required string UserName { get; init; }

    public required string DisplayName { get; init; }

    /// <summary>Location of the home set aside, and null for an account that never stored a file.</summary>
    public Guid? LocationId { get; init; }

    /// <summary>Bytes set aside, home and trash together, links inside not counted.</summary>
    public long SizeBytes { get; init; }

    /// <summary>User name of the administrator who deleted the account.</summary>
    public required string DeletedBy { get; init; }

    public DateTimeOffset DeletedAt { get; init; }
}
