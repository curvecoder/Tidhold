namespace Tidhold.Server.Data;

/// <summary>A folder declared by an administrator to hold user files (ADR 0003, ADR 0008).</summary>
internal sealed class StorageLocation
{
    public Guid Id { get; init; }

    public required string Name { get; set; }

    /// <summary>Absolute path of the folder on the server, in full form.</summary>
    public required string RootPath { get; init; }

    /// <summary>Whether new homes are created here. Exactly one location is the default.</summary>
    public bool IsDefault { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Whether a file on the disk names this location, so that an absent disk is told from an empty one (ADR 0059).</summary>
    public StorageMarker Marker { get; set; }
}

/// <summary>What is known of the file that names a storage location on its disk. Stored as a number: never renumber.</summary>
internal enum StorageMarker
{
    /// <summary>A location of an earlier version, not marked yet. It is available when its folder is there.</summary>
    None = 0,

    /// <summary>Its homes were not on the disk when the server started: the disk is absent, and is marked once they show.</summary>
    Awaited = 1,

    /// <summary>The file was written. Without it, the disk is absent.</summary>
    Written = 2,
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
