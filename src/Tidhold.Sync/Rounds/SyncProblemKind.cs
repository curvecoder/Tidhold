namespace Tidhold.Sync.Rounds;

/// <summary>Why an entry is left alone.</summary>
internal enum SyncProblemKind
{
    /// <summary>An entry that cannot be read, or a name that another one takes once the case is left aside.</summary>
    CannotBeHeld,

    /// <summary>A link to another place. It is never followed, as it may lead out of the folder.</summary>
    Link,

    /// <summary>A name one of the two sides cannot hold, for its characters, its length or a word Windows keeps for itself.</summary>
    Name,

    /// <summary>The server refuses it, as when the space of the account is full.</summary>
    Refused,

    /// <summary>It is larger than the server allows.</summary>
    TooLarge,

    /// <summary>The system does not let the user read or write it.</summary>
    NoAccess,

    /// <summary>Another program holds it open, or the disk is full.</summary>
    DiskRefuses,

    /// <summary>It was changed or added here, in a share whose owner lets the user read only.</summary>
    ReadOnly,

    /// <summary>A folder that holds something left out, while the server has a file of its name.</summary>
    HeldFolder,
}
