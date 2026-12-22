namespace Tidhold.Server.Data;

/// <summary>What a single-use account link lets its holder do.</summary>
internal enum AccountLinkPurpose
{
    /// <summary>Choose the first password of an account an administrator created.</summary>
    Invitation,

    /// <summary>Choose a new password after forgetting the old one.</summary>
    PasswordReset,

    /// <summary>
    /// Take back an administrator account with the link of <c>tidholdctl recover-admin</c> (ADR 0040). tidholdctl made the
    /// token, and the server only ever saw its hash.
    /// </summary>
    AdministratorRecovery,
}

/// <summary>
/// A link an administrator, or tidholdctl, hands over to let someone set the password of an account (ADR 0006). Only the hash of the token
/// is stored, so a copy of the database does not give working links.
/// </summary>
internal sealed class AccountLink
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public AccountLinkPurpose Purpose { get; init; }

    /// <summary>SHA-256 of the token.</summary>
    public required byte[] TokenHash { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }
}
