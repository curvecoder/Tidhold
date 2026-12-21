namespace Tidhold.Server.Data;

/// <summary>A file or folder deleted from its owner's home, kept in the trash of a storage location (ADR 0019).</summary>
internal sealed class TrashItem
{
    public Guid Id { get; init; }

    /// <summary>Owner of the home the entry was deleted from. Only the owner sees and restores it.</summary>
    public Guid OwnerId { get; init; }

    /// <summary>Storage location whose trash folder holds the entry.</summary>
    public Guid LocationId { get; init; }

    /// <summary>Path the entry had in the home, with '/' separators.</summary>
    public required string Path { get; init; }

    public required string Name { get; init; }

    public bool IsFolder { get; init; }

    /// <summary>Bytes of the file, or of all files of the folder.</summary>
    public long Size { get; init; }

    /// <summary>User name of who deleted the entry, kept as text so it stays readable after that account is gone.</summary>
    public required string DeletedBy { get; init; }

    public DateTimeOffset DeletedAt { get; init; }
}
