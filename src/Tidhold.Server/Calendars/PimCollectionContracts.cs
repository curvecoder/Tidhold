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
