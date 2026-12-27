using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Tidhold.Server.Files;
using static Tidhold.Server.Calendars.PimXml;

namespace Tidhold.Server.Calendars;

/// <summary>Something a PROPFIND or a REPORT describes: the principal, a home, a collection or an object.</summary>
internal abstract record PimResource(string Href);

internal sealed record PrincipalResource(string Href, string DisplayName) : PimResource(Href);

internal sealed record HomeResource(string Href, PimKind Kind) : PimResource(Href);

internal sealed record CollectionResource(string Href, OpenedCollection Opened) : PimResource(Href);

internal sealed record ObjectResource(string Href, PimKind Kind, PimObject Item) : PimResource(Href);

/// <summary>
/// The properties of calendars and contacts that clients ask for (ADR 0045). A property the server does not hold is answered
/// 404 in its own <c>propstat</c>, as RFC 4918 asks, and clients go on without it.
/// </summary>
internal sealed class PimPropertyReader(HttpContext context, int maximumObjectBytes)
{
    private static readonly XName ResourceType = WebDav + "resourcetype";
    private static readonly XName DisplayName = WebDav + "displayname";
    private static readonly XName CurrentUserPrincipal = WebDav + "current-user-principal";
    private static readonly XName PrincipalUrl = WebDav + "principal-URL";
    private static readonly XName Owner = WebDav + "owner";
    private static readonly XName Privileges = WebDav + "current-user-privilege-set";
    private static readonly XName SupportedReports = WebDav + "supported-report-set";
    private static readonly XName SyncToken = WebDav + "sync-token";
    private static readonly XName EntityTag = WebDav + "getetag";
    private static readonly XName ContentType = WebDav + "getcontenttype";
    private static readonly XName ContentLength = WebDav + "getcontentlength";
    private static readonly XName LastModified = WebDav + "getlastmodified";
    private static readonly XName CalendarHome = CalDav + "calendar-home-set";
    private static readonly XName AddressBookHome = CardDav + "addressbook-home-set";
    private static readonly XName Components = CalDav + "supported-calendar-component-set";
    private static readonly XName AddressData = CardDav + "supported-address-data";
    private static readonly XName CalendarSize = CalDav + "max-resource-size";
    private static readonly XName CardSize = CardDav + "max-resource-size";
    private static readonly XName CollectionTag = CalendarServer + "getctag";
    private static readonly XName Color = AppleCalendar + "calendar-color";

    /// <summary>The text of a calendar object, asked in a PROPFIND or a REPORT.</summary>
    public static readonly XName CalendarData = CalDav + "calendar-data";

    /// <summary>The text of a card, asked in a PROPFIND or a REPORT.</summary>
    public static readonly XName CardData = CardDav + "address-data";

    private static readonly XName[] PrincipalDefaults = [ResourceType, DisplayName, CurrentUserPrincipal, PrincipalUrl, CalendarHome, AddressBookHome];
    private static readonly XName[] HomeDefaults = [ResourceType, DisplayName, CurrentUserPrincipal, Privileges];
    private static readonly XName[] CollectionDefaults = [ResourceType, DisplayName, Privileges, SupportedReports, CollectionTag, SyncToken, Components, AddressData, Color];
    private static readonly XName[] ObjectDefaults = [ResourceType, EntityTag, ContentType, ContentLength, LastModified];

    private static readonly string[] OwnerPrivileges = ["read", "write", "write-properties", "write-content", "bind", "unbind", "read-current-user-privilege-set"];
    private static readonly string[] WriterPrivileges = ["read", "write-content", "bind", "unbind", "read-current-user-privilege-set"];
    private static readonly string[] ReaderPrivileges = ["read", "read-current-user-privilege-set"];

    /// <summary>The sync token of a collection, which is also its collection tag: its id and its revision.</summary>
    public static string SyncTokenOf(PimCollection collection) => SyncTokenOf(collection.Id, collection.Revision);

    public static string SyncTokenOf(Guid collectionId, long revision) =>
        $"urn:tidhold:sync:{collectionId.ToString("N", CultureInfo.InvariantCulture)}:{revision.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// The token of a page. During a first reading it also carries the revision that reading began at: what was removed
    /// before was never sent, so the rest can be read even when those removals are no longer known.
    /// </summary>
    public static string SyncTokenOf(Guid collectionId, PimChangePage page) =>
        page.RemovalsSince > page.Revision
            ? string.Create(CultureInfo.InvariantCulture, $"{SyncTokenOf(collectionId, page.Revision)}-{page.RemovalsSince}")
            : SyncTokenOf(collectionId, page.Revision);

    /// <summary>The media type of the objects of a kind.</summary>
    public static string MediaTypeOf(PimKind kind) => kind == PimKind.Calendar ? "text/calendar; charset=utf-8" : "text/vcard; charset=utf-8";

    /// <summary>
    /// The <c>response</c> of a resource with the properties asked, or, when none were named (an empty PROPFIND or
    /// <c>allprop</c>), the ones it holds.
    /// </summary>
    public XElement Response(PimResource resource, IReadOnlyCollection<XName>? asked)
    {
        var found = new List<XElement>();
        var missing = new List<XName>();
        foreach (var name in asked ?? DefaultsOf(resource))
        {
            if (Value(resource, name) is { } value)
            {
                found.Add(value);
            }
            else if (asked is not null)
            {
                missing.Add(name);
            }
        }

        return PimXml.Response(resource.Href, found, missing);
    }

    private static XName[] DefaultsOf(PimResource resource) => resource switch
    {
        PrincipalResource => PrincipalDefaults,
        HomeResource => HomeDefaults,
        CollectionResource => CollectionDefaults,
        _ => ObjectDefaults,
    };

    private XElement? Value(PimResource resource, XName name)
    {
        if (name == CurrentUserPrincipal)
        {
            return Href(name, PimPaths.PrincipalHref(context));
        }

        return resource switch
        {
            PrincipalResource principal => PrincipalValue(principal, name),
            HomeResource home => HomeValue(home, name),
            CollectionResource collection => CollectionValue(collection.Opened, name),
            ObjectResource item => ObjectValue(item, name),
            _ => null,
        };
    }

    private XElement? PrincipalValue(PrincipalResource principal, XName name)
    {
        if (name == ResourceType)
        {
            return new XElement(name, new XElement(WebDav + "principal"));
        }

        if (name == DisplayName)
        {
            return new XElement(name, principal.DisplayName);
        }

        if (name == PrincipalUrl)
        {
            return Href(name, principal.Href);
        }

        if (name == CalendarHome)
        {
            return Href(name, PimPaths.HomeHref(context, PimKind.Calendar));
        }

        return name == AddressBookHome ? Href(name, PimPaths.HomeHref(context, PimKind.AddressBook)) : null;
    }

    private XElement? HomeValue(HomeResource home, XName name)
    {
        if (name == ResourceType)
        {
            return new XElement(name, new XElement(WebDav + "collection"));
        }

        if (name == DisplayName)
        {
            return new XElement(name, home.Kind == PimKind.Calendar ? "Calendars" : "Contacts");
        }

        if (name == Owner)
        {
            return Href(name, PimPaths.PrincipalHref(context));
        }

        return name == Privileges ? PrivilegeSet(ReaderPrivileges) : null;
    }

    private XElement? CollectionValue(OpenedCollection opened, XName name)
    {
        var collection = opened.Collection;
        var isCalendar = collection.Kind == PimKind.Calendar;
        return name switch
        {
            _ when name == ResourceType => new XElement(name, new XElement(WebDav + "collection"), new XElement(isCalendar ? CalDav + "calendar" : CardDav + "addressbook")),
            _ when name == DisplayName => new XElement(name, XmlCharacters.Keep(opened.IsOwner ? collection.Name : $"{collection.Name} ({opened.OwnerName})")),
            _ when name == Owner && opened.IsOwner => Href(name, PimPaths.PrincipalHref(context)),
            _ when name == Privileges => PrivilegeSet(PrivilegesOf(opened.Access)),
            _ when name == SupportedReports => ReportSet(isCalendar),
            _ when name == SyncToken || name == CollectionTag => new XElement(name, SyncTokenOf(collection)),
            _ when name == Components && isCalendar => new XElement(name, new XElement(CalDav + "comp", new XAttribute("name", PimComponents.Event)), new XElement(CalDav + "comp", new XAttribute("name", PimComponents.Task))),
            _ when name == AddressData && !isCalendar => new XElement(name, VCardParser.Versions.Select(version => new XElement(CardDav + "address-data-type", new XAttribute("content-type", VCardParser.MediaType), new XAttribute("version", version)))),
            _ when (name == CalendarSize && isCalendar) || (name == CardSize && !isCalendar) => new XElement(name, maximumObjectBytes.ToString(CultureInfo.InvariantCulture)),
            _ when name == Color && isCalendar && collection.Color is { } color => new XElement(name, color),
            _ => null,
        };
    }

    private static XElement? ObjectValue(ObjectResource resource, XName name)
    {
        var item = resource.Item;
        return name switch
        {
            _ when name == ResourceType => new XElement(name),
            _ when name == EntityTag => new XElement(name, PimObjectStore.TagOf(item.Revision).Tag.ToString()),
            _ when name == ContentType => new XElement(name, MediaTypeOf(resource.Kind)),
            _ when name == ContentLength => new XElement(name, item.Size.ToString(CultureInfo.InvariantCulture)),
            _ when name == LastModified => new XElement(name, item.ModifiedAt.ToUniversalTime().ToString("R", CultureInfo.InvariantCulture)),
            _ when (name == CalendarData && resource.Kind == PimKind.Calendar) || (name == CardData && resource.Kind == PimKind.AddressBook) => new XElement(name, XmlCharacters.Keep(item.Data)),
            _ => null,
        };
    }

    private static string[] PrivilegesOf(SpaceAccess access) => access switch
    {
        SpaceAccess.Owner => OwnerPrivileges,
        SpaceAccess.Write or SpaceAccess.Manage => WriterPrivileges,
        _ => ReaderPrivileges,
    };

    private static XElement PrivilegeSet(IEnumerable<string> privileges) =>
        new(Privileges, privileges.Select(privilege => new XElement(WebDav + "privilege", new XElement(WebDav + privilege))));

    private static XElement ReportSet(bool isCalendar)
    {
        XName[] reports = isCalendar
            ? [CalDav + "calendar-multiget", CalDav + "calendar-query", WebDav + "sync-collection"]
            : [CardDav + "addressbook-multiget", CardDav + "addressbook-query", WebDav + "sync-collection"];
        return new XElement(SupportedReports, reports.Select(report => new XElement(WebDav + "supported-report", new XElement(WebDav + "report", new XElement(report)))));
    }
}
