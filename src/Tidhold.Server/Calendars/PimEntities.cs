using Tidhold.Server.Data;

namespace Tidhold.Server.Calendars;

/// <summary>What a collection holds: events and tasks, or cards.</summary>
internal enum PimKind
{
    Calendar = 1,
    AddressBook = 2,
}

/// <summary>A calendar or an address book of one account (ADR 0045).</summary>
internal sealed class PimCollection
{
    public Guid Id { get; init; }

    public Guid OwnerId { get; init; }

    public PimKind Kind { get; init; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Color clients show, as <c>#RRGGBB</c> or <c>#RRGGBBAA</c>, or null when none was chosen.</summary>
    public string? Color { get; set; }

    /// <summary>
    /// Whether it is the one made at first use. A filtered unique index keeps one per account and kind. A delete clears it,
    /// so that the account gets a new one while this one waits in the trash.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>Raised by every change of one of its objects. The sync token and the collection tag name it.</summary>
    public long Revision { get; set; }

    /// <summary>Revision of the newest removal forgotten: a sync token older than this one cannot list every removal.</summary>
    public long PrunedRevision { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>When its owner deleted it, or null. A deleted collection waits in the trash, out of every listing and share (ADR 0048).</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>An event, a task or a card: the text the client sent, and the fields the server answers queries with.</summary>
internal sealed class PimObject
{
    public Guid Id { get; init; }

    public Guid CollectionId { get; init; }

    /// <summary>Last segment of its address, as the client chose it.</summary>
    public string Name { get; init; } = string.Empty;

    public string Uid { get; set; } = string.Empty;

    /// <summary><c>VEVENT</c>, <c>VTODO</c> or <c>VCARD</c>.</summary>
    public string Component { get; set; } = string.Empty;

    /// <summary>Earliest time it may cover, in UTC ticks, or null when it has no start the server can tell.</summary>
    public long? StartTicks { get; set; }

    /// <summary>Latest time it may cover, in UTC ticks, or null when it has no end, such as a repeating event.</summary>
    public long? EndTicks { get; set; }

    public string Data { get; set; } = string.Empty;

    /// <summary>Bytes of <see cref="Data"/> in UTF-8, counted in the storage of the collection's owner.</summary>
    public long Size { get; set; }

    /// <summary>Revision of the collection at its last change, which is also its entity tag.</summary>
    public long Revision { get; set; }

    public DateTimeOffset ModifiedAt { get; set; }
}

/// <summary>A deleted object, remembered for the clients that sync the changes of its collection.</summary>
internal sealed class PimRemoval
{
    public Guid Id { get; init; }

    public Guid CollectionId { get; init; }

    public string Name { get; init; } = string.Empty;

    public long Revision { get; init; }

    public DateTimeOffset RemovedAt { get; init; }
}

/// <summary>A right on a collection, read or write, given to exactly one user or one group.</summary>
internal sealed class PimGrant
{
    public Guid Id { get; init; }

    public Guid CollectionId { get; init; }

    public Guid? UserId { get; init; }

    public Guid? GroupId { get; init; }

    public ShareRight Right { get; set; }

    public DateTimeOffset CreatedAt { get; init; }
}
