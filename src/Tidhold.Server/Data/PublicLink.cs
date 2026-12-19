namespace Tidhold.Server.Data;

/// <summary>A link that opens a file or a folder of its owner's home without an account (ADR 0010).</summary>
internal sealed class PublicLink
{
    public Guid Id { get; set; }

    public Guid OwnerId { get; set; }

    /// <summary>Path of the file or folder relative to the owner's home, with '/' separators.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Whether the link was made for a folder; a file found at the path instead does not open.</summary>
    public bool IsFolder { get; set; }

    /// <summary>SHA-256 of the token; the token itself is shown once and never stored.</summary>
    public byte[] TokenHash { get; set; } = [];

    /// <summary>Hash of the link password, or null when the link has none.</summary>
    public string? PasswordHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Number of file downloads allowed, or null for no limit.</summary>
    public int? DownloadLimit { get; set; }

    public int Downloads { get; set; }
}
