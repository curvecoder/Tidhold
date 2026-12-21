namespace Tidhold.Server.Dav;

/// <summary>A password that opens the files of one account over WebDAV, and nothing else (ADR 0027).</summary>
internal sealed class AppPassword
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Name the user gave, such as the device it is typed into.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>SHA-256 of the password in its normal form; the password itself is shown once and never stored.</summary>
    public byte[] SecretHash { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Last request it opened, written at most once per <c>LastUsedUpdateInterval</c>.</summary>
    public DateTimeOffset? LastUsedAt { get; set; }
}
