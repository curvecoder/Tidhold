namespace Tidhold.Server.Activity;

/// <summary>An address an account asked its digests to go to, waiting for the code mailed to it (ADR 0034).</summary>
internal sealed class EmailConfirmation
{
    public Guid UserId { get; set; }

    public string Address { get; set; } = string.Empty;

    /// <summary>SHA-256 of the account and the code, never the code itself.</summary>
    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Wrong codes tried so far.</summary>
    public int Attempts { get; set; }
}
