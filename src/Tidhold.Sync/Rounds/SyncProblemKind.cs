namespace Tidhold.Sync.Rounds;

/// <summary>Why an entry is left alone.</summary>
internal enum SyncProblemKind
{
    /// <summary>A link, an entry that cannot be read, or a name one of the two sides cannot hold.</summary>
    CannotBeHeld,

    /// <summary>The server refuses it, as when the space of the account is full.</summary>
    Refused,

    /// <summary>The system does not let the user read or write it.</summary>
    NoAccess,

    /// <summary>Another program holds it open, or the disk is full.</summary>
    DiskRefuses,

    /// <summary>It was changed or added here, in a share whose owner lets the user read only.</summary>
    ReadOnly,
}
