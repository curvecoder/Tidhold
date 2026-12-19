namespace Tidhold.Server.Data;

/// <summary>A folder declared by an administrator to hold user files (ADR 0003, ADR 0008).</summary>
internal sealed class StorageLocation
{
    public Guid Id { get; init; }

    public required string Name { get; set; }

    /// <summary>Absolute path of the folder on the server, in full form.</summary>
    public required string RootPath { get; init; }

    /// <summary>Whether new homes are created here; exactly one location is the default.</summary>
    public bool IsDefault { get; set; }

    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>Where a user's files live: a location and a folder relative to it, so that moving a user changes this row only.</summary>
internal sealed class UserHome
{
    public Guid UserId { get; init; }

    public Guid LocationId { get; set; }

    /// <summary>Folder relative to the location root, with <c>/</c> as separator.</summary>
    public required string Folder { get; set; }

    public DateTimeOffset CreatedAt { get; init; }
}
