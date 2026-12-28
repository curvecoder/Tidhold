using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace Tidhold.Ctl.Tests;

/// <summary>
/// A Nextcloud that answers the calls of <c>tidholdctl import-nextcloud</c> from memory: the user API, CalDAV, CardDAV and
/// the WebDAV files of one account, signed in with an app password.
/// </summary>
internal sealed class FakeNextcloud : HttpMessageHandler
{
    public const string Password = "app-password-of-ana";

    private static readonly XNamespace Dav = "DAV:";
    private static readonly XNamespace Owncloud = "http://owncloud.org/ns";
    private static readonly XNamespace CalDav = "urn:ietf:params:xml:ns:caldav";
    private static readonly XNamespace CardDav = "urn:ietf:params:xml:ns:carddav";
    private static readonly XNamespace Apple = "http://apple.com/ns/ical/";

    public string Root { get; init; } = "/";

    public string AccountId { get; init; } = "ana";

    /// <summary>The name the account signs in with, when it differs from its identifier.</summary>
    public string? LoginName { get; init; }

    /// <summary>Sizes the listing announces in place of the real ones, by path.</summary>
    public Dictionary<string, long> AnnouncedLengths { get; } = new(StringComparer.Ordinal);

    /// <summary>Addresses of further calendars the listing names, such as one on another server.</summary>
    public List<string> ExtraCalendarHrefs { get; } = [];

    public string DisplayName { get; init; } = "Ana Martin";

    public string Email { get; init; } = "ana@example.org";

    /// <summary>Calendars by their slug: display name, color, owner principal, export.</summary>
    public Dictionary<string, (string Name, string Color, string Owner, string Export)> Calendars { get; } = new(StringComparer.Ordinal);

    /// <summary>Address books by their slug: display name, owner principal, export.</summary>
    public Dictionary<string, (string Name, string Owner, string Export)> AddressBooks { get; } = new(StringComparer.Ordinal);

    /// <summary>Files by their path below the account's root, with slashes.</summary>
    public Dictionary<string, (byte[] Content, DateTimeOffset Modified, string Permissions)> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Folders by their path below the account's root, with their permissions.</summary>
    public Dictionary<string, string> Folders { get; } = new(StringComparer.Ordinal);

    public List<string> Requests { get; } = [];

    /// <summary>Files whose download breaks after its first byte, as a lost connection does.</summary>
    public HashSet<string> BrokenDownloads { get; } = new(StringComparer.Ordinal);

    /// <summary>When set, the bytes every PROPFIND answers, in place of a listing, to stand for a broken or hostile server.</summary>
    public byte[]? PropFindAnswer { get; init; }

    public void AddFile(string path, string content, DateTimeOffset modified, string permissions = "RGDNVW")
    {
        Files[path] = (Encoding.UTF8.GetBytes(content), modified, permissions);
        var folder = path;
        while (folder.LastIndexOf('/') is > 0 and var slash)
        {
            folder = folder[..slash];
            Folders.TryAdd(folder, "RGDNVCK");
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var target = request.RequestUri ?? throw new InvalidOperationException("A request without an address.");
        Requests.Add($"{request.Method} {target.PathAndQuery}");
        if (request.Headers.Authorization is not { Scheme: "Basic" } authorization
            || !string.Equals(Encoding.UTF8.GetString(Convert.FromBase64String(authorization.Parameter ?? string.Empty)), $"{LoginName ?? AccountId}:{Password}", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        var path = Uri.UnescapeDataString(target.AbsolutePath);
        if (!path.StartsWith(Root, StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var local = path[Root.Length..];
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        if (PropFindAnswer is { } answer && string.Equals(request.Method.Method, "PROPFIND", StringComparison.Ordinal))
        {
            return new HttpResponseMessage((HttpStatusCode)207) { Content = new ByteArrayContent(answer) };
        }

        return (request.Method.Method, local) switch
        {
            ("GET", "ocs/v2.php/cloud/user") when request.Headers.Contains("OCS-APIRequest") => Json(new
            {
                ocs = new { data = new Dictionary<string, object>(StringComparer.Ordinal) { ["id"] = AccountId, ["display-name"] = DisplayName, ["email"] = Email } },
            }),
            ("PROPFIND", _) when string.Equals(local, $"remote.php/dav/calendars/{AccountId}/", StringComparison.Ordinal) => Collections(local, body, CalendarResponses()),
            ("PROPFIND", _) when string.Equals(local, $"remote.php/dav/addressbooks/users/{AccountId}/", StringComparison.Ordinal) => Collections(local, body, AddressBookResponses()),
            ("PROPFIND", _) when local.StartsWith($"remote.php/dav/files/{AccountId}/", StringComparison.Ordinal) => Folder(local),
            ("GET", _) when string.Equals(target.Query, "?export", StringComparison.Ordinal) => Export(local),
            ("GET", _) when local.StartsWith($"remote.php/dav/files/{AccountId}/", StringComparison.Ordinal) => Download(local),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    private static HttpResponseMessage Json(object value) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

    private HttpResponseMessage Collections(string local, string body, IEnumerable<XElement> responses)
    {
        if (!body.Contains("propfind", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        return MultiStatus([Response(Root + local, new XElement(Dav + "resourcetype", new XElement(Dav + "collection"))), .. responses]);
    }

    private IEnumerable<XElement> CalendarResponses()
    {
        foreach (var (slug, (name, color, owner, _)) in Calendars)
        {
            yield return Response(
                $"{Root}remote.php/dav/calendars/{AccountId}/{Uri.EscapeDataString(slug)}/",
                new XElement(Dav + "resourcetype", new XElement(Dav + "collection"), new XElement(CalDav + "calendar")),
                new XElement(Dav + "displayname", name),
                new XElement(Apple + "calendar-color", color),
                new XElement(Owncloud + "owner-principal", owner));
        }

        foreach (var href in ExtraCalendarHrefs)
        {
            yield return Response(
                href,
                new XElement(Dav + "resourcetype", new XElement(Dav + "collection"), new XElement(CalDav + "calendar")),
                new XElement(Dav + "displayname", "Elsewhere"),
                new XElement(Owncloud + "owner-principal", $"principals/users/{AccountId}/"));
        }

        yield return Response(
            $"{Root}remote.php/dav/calendars/{AccountId}/inbox/",
            new XElement(Dav + "resourcetype", new XElement(Dav + "collection"), new XElement(CalDav + "schedule-inbox")));
    }

    private IEnumerable<XElement> AddressBookResponses()
    {
        foreach (var (slug, (name, owner, _)) in AddressBooks)
        {
            yield return Response(
                $"{Root}remote.php/dav/addressbooks/users/{AccountId}/{Uri.EscapeDataString(slug)}/",
                new XElement(Dav + "resourcetype", new XElement(Dav + "collection"), new XElement(CardDav + "addressbook")),
                new XElement(Dav + "displayname", name),
                new XElement(Owncloud + "owner-principal", owner));
        }
    }

    private HttpResponseMessage Export(string local)
    {
        var parts = local.TrimEnd('/').Split('/');
        var slug = parts[^1];
        if (local.StartsWith($"remote.php/dav/calendars/{AccountId}/", StringComparison.Ordinal) && Calendars.TryGetValue(slug, out var calendar))
        {
            return Text(calendar.Export, "text/calendar");
        }

        return AddressBooks.TryGetValue(slug, out var book) ? Text(book.Export, "text/vcard") : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Folder(string local)
    {
        var folder = local[$"remote.php/dav/files/{AccountId}/".Length..].TrimEnd('/');
        if (folder.Length > 0 && !Folders.ContainsKey(folder))
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var prefix = folder.Length == 0 ? string.Empty : folder + "/";
        var responses = new List<XElement> { Response(Href(folder, isFolder: true), new XElement(Dav + "resourcetype", new XElement(Dav + "collection"))) };
        foreach (var (path, permissions) in Folders.Where(entry => IsChild(prefix, entry.Key)))
        {
            responses.Add(Response(
                Href(path, isFolder: true),
                new XElement(Dav + "resourcetype", new XElement(Dav + "collection")),
                new XElement(Dav + "getlastmodified", DateTimeOffset.UnixEpoch.ToString("r", CultureInfo.InvariantCulture)),
                new XElement(Owncloud + "permissions", permissions)));
        }

        foreach (var (path, (content, modified, permissions)) in Files.Where(entry => IsChild(prefix, entry.Key)))
        {
            responses.Add(Response(
                Href(path, isFolder: false),
                new XElement(Dav + "resourcetype"),
                new XElement(Dav + "getcontentlength", AnnouncedLengths.GetValueOrDefault(path, content.Length).ToString(CultureInfo.InvariantCulture)),
                new XElement(Dav + "getlastmodified", modified.ToString("r", CultureInfo.InvariantCulture)),
                new XElement(Owncloud + "permissions", permissions)));
        }

        return MultiStatus(responses);
    }

    private HttpResponseMessage Download(string local)
    {
        var path = local[$"remote.php/dav/files/{AccountId}/".Length..];
        if (BrokenDownloads.Contains(path))
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new LostConnectionStream()) };
        }

        return Files.TryGetValue(path, out var file)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file.Content) }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private string Href(string path, bool isFolder)
    {
        var escaped = string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));
        var href = $"{Root}remote.php/dav/files/{AccountId}/{escaped}";
        return isFolder && !href.EndsWith('/') ? href + "/" : href;
    }

    private static bool IsChild(string prefix, string path) =>
        path.StartsWith(prefix, StringComparison.Ordinal) && path.Length > prefix.Length && !path[prefix.Length..].Contains('/', StringComparison.Ordinal);

    private static XElement Response(string href, params XElement[] properties) =>
        new(Dav + "response",
            new XElement(Dav + "href", href),
            new XElement(Dav + "propstat", new XElement(Dav + "prop", properties), new XElement(Dav + "status", "HTTP/1.1 200 OK")));

    private static HttpResponseMessage MultiStatus(IEnumerable<XElement> responses)
    {
        var document = new XDocument(new XElement(
            Dav + "multistatus",
            new XAttribute(XNamespace.Xmlns + "d", Dav),
            new XAttribute(XNamespace.Xmlns + "oc", Owncloud),
            responses));
        var content = new StringContent(document.ToString(), Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/xml") { CharSet = "utf-8" };
        return new HttpResponseMessage((HttpStatusCode)207) { Content = content };
    }

    private static HttpResponseMessage Text(string text, string mediaType) =>
        new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, mediaType) };

    private sealed class LostConnectionStream : MemoryStream
    {
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) => Task.FromException(Lost());

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromException<int>(Lost());

        private static HttpIOException Lost() => new(HttpRequestError.ResponseEnded, "The response ended prematurely.");
    }
}
