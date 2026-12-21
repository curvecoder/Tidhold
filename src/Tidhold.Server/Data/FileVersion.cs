namespace Tidhold.Server.Data;

/// <summary>A previous content of a file, kept when the file was replaced (ADR 0028).</summary>
internal sealed class FileVersion
{
    public Guid Id { get; init; }

    /// <summary>Owner of the home the file is in; the version counts in that account's storage.</summary>
    public Guid OwnerId { get; init; }

    /// <summary>Storage location whose trash folder holds the content.</summary>
    public Guid LocationId { get; init; }

    /// <summary>Path of the file in the home, with '/' separators; follows the file when it is moved or renamed.</summary>
    public required string Path { get; set; }

    public long Size { get; init; }

    /// <summary>When this content was last written, before it was replaced.</summary>
    public DateTimeOffset ModifiedAt { get; init; }

    /// <summary>User name of who replaced it, kept as text so it stays readable after that account is gone.</summary>
    public required string ReplacedBy { get; init; }

    public DateTimeOffset ReplacedAt { get; init; }
}
