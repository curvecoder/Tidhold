using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>A calendar or an address book to create.</summary>
/// <param name="Kind"><c>calendar</c> or <c>addressbook</c>.</param>
internal sealed record CreateCollectionRequest(string? Kind = null, string? Name = null);

/// <summary>A new name, a new color, or both, for a collection. A missing value is left as it is.</summary>
internal sealed record ChangeCollectionRequest(string? Name = null, string? Color = null);

/// <summary>A calendar or an address book the account owns, with its address for clients and the rights it gave.</summary>
internal sealed record OwnedCollection(Guid Id, string Kind, string Name, string? Color, string Href, IReadOnlyList<GrantSummary> Grants);

/// <summary>A calendar or an address book another account shares with this one.</summary>
internal sealed record SharedCollection(Guid Id, string Kind, string Name, string OwnerName, string Right, string Href);

/// <summary>The calendars and address books an account owns, and the ones shared with it.</summary>
internal sealed record CollectionList(IReadOnlyList<OwnedCollection> Owned, IReadOnlyList<SharedCollection> Shared);

/// <summary>The id of a new collection, and its address for clients.</summary>
internal sealed record CollectionCreated(Guid Id, string Href);

/// <summary>The words the API uses for kinds of collections.</summary>
internal static class PimKindText
{
    public const string Calendar = "calendar";

    public const string AddressBook = "addressbook";

    public static string Of(PimKind kind) => kind == PimKind.Calendar ? Calendar : AddressBook;

    public static PimKind? Parse(string? text) => text switch
    {
        Calendar => PimKind.Calendar,
        AddressBook => PimKind.AddressBook,
        _ => null,
    };
}

/// <summary>An object of an imported file that was not stored, and why.</summary>
/// <param name="Position">Its rank in the file, from 1.</param>
/// <param name="Label">The name of the card or the summary of the event, empty when it has none.</param>
/// <param name="Reason">One of <c>not-valid</c>, <c>unsupported-component</c>, <c>unsupported-version</c>, <c>too-large</c>, <c>duplicate-uid</c>, <c>occurrence-only</c>.</param>
internal sealed record ImportRefusal(int Position, string Label, string Reason);

/// <summary>
/// What an import of an <c>.ics</c> or a <c>.vcf</c> file did: objects added, objects replaced because the collection held
/// their <c>UID</c>, objects the collection already held word for word, objects refused (the first ones listed with their reason), and why it stopped early, if it did.
/// </summary>
/// <param name="Stopped"><c>collection-full</c> or <c>quota</c> when the import stopped before its end, else null.</param>
/// <param name="NotImported">Objects of the file left unwritten after the stop.</param>
internal sealed record ImportReport(int Imported, int Updated, int Unchanged, int RefusedCount, IReadOnlyList<ImportRefusal> Refused, string? Stopped, int NotImported);

/// <summary>The words the import report uses for a stop before the end of the file.</summary>
internal static class ImportStops
{
    public const string CollectionFull = "collection-full";

    public const string Quota = "quota";
}
