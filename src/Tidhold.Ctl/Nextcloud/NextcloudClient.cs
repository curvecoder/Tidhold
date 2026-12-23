using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Tidhold.Ctl.Nextcloud;

/// <summary>
/// Reads one account of a Nextcloud with an app password: its names, the calendars and address books it owns, and its files,
/// over the user API, CalDAV, CardDAV and WebDAV (ADR 0052).
/// </summary>
internal sealed class NextcloudClient(HttpClient http, NextcloudServer server, long maximumListingBytes)
{
    private const int CopyBufferBytes = 81920;

    private static readonly XNamespace Dav = "DAV:";
    private static readonly HttpMethod PropFind = new("PROPFIND");

    // Nextcloud's own namespace and Apple's, which CalDAV clients use for colors. They name the properties, not addresses.
    private static readonly string Owncloud = $"{Uri.UriSchemeHttp}://owncloud.org/ns";
    private static readonly string AppleCalendar = $"{Uri.UriSchemeHttp}://apple.com/ns/ical/";

    // The properties tidholdctl reads. The answers are matched on the local name of each property, which is unique among them.
    private static readonly string PropFindBody = $$"""
        <?xml version="1.0" encoding="utf-8"?>
        <d:propfind xmlns:d="DAV:" xmlns:oc="{{Owncloud}}" xmlns:x1="{{AppleCalendar}}">
          <d:prop>
            <d:resourcetype /><d:displayname /><d:getcontentlength /><d:getlastmodified />
            <oc:permissions /><oc:owner-principal /><x1:calendar-color />
          </d:prop>
        </d:propfind>
        """;

    // The paths of the API resolve below the address only when it ends with a slash, as for a Nextcloud served in a folder.
    private readonly Uri root = server.Address.AbsolutePath.EndsWith('/') ? server.Address : new UriBuilder(server.Address) { Path = $"{server.Address.AbsolutePath}/" }.Uri;

    // Made by Nextcloud from the contacts, or listing the accounts of the server: not the account's own.
    private static readonly string[] GeneratedCollections = ["contact_birthdays", "z-server-generated--system"];

    /// <summary>The account the app password signs in.</summary>
    public async Task<NextcloudAccount> GetAccountAsync(CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, new Uri(root, "ocs/v2.php/cloud/user?format=json"));
        request.Headers.Add("OCS-APIRequest", "true");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await SendAsync(request, "the account", HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        using var stream = await ReadListingAsync(response, "the account", cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return AccountOf(document.RootElement.GetProperty("ocs").GetProperty("data"));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new NextcloudException($"Nextcloud answered something other than its user API at {server.Address}: {exception.Message}");
        }
    }

    /// <summary>The calendars and address books the account owns, without those others share with it or Nextcloud makes.</summary>
    public async Task<IReadOnlyList<NextcloudCollectionInfo>> ListCollectionsAsync(string accountId, CancellationToken cancellationToken)
    {
        var escaped = Uri.EscapeDataString(accountId);
        var calendars = await ListCollectionsAsync(accountId, $"remote.php/dav/calendars/{escaped}/", NextcloudCollectionKind.Calendar, cancellationToken).ConfigureAwait(false);
        var books = await ListCollectionsAsync(accountId, $"remote.php/dav/addressbooks/users/{escaped}/", NextcloudCollectionKind.AddressBook, cancellationToken).ConfigureAwait(false);
        return [.. calendars, .. books];
    }

    /// <summary>The <c>.ics</c> or <c>.vcf</c> export of <paramref name="collection"/>, or null when it is larger than <paramref name="maximumBytes"/>.</summary>
    public async Task<byte[]?> ExportAsync(NextcloudCollectionInfo collection, long maximumBytes, CancellationToken cancellationToken)
    {
        var address = new UriBuilder(collection.Address) { Query = "export" }.Uri;
        using var request = Request(HttpMethod.Get, address);
        using var response = await SendAsync(request, $"the export of {collection.Name}", HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > maximumBytes)
        {
            return null;
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var export = new MemoryStream();
            var buffer = new byte[CopyBufferBytes];
            while (await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is var read and > 0)
            {
                if (export.Length + read > maximumBytes)
                {
                    return null;
                }

                await export.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            return export.ToArray();
        }
    }

    /// <summary>The files and folders in <paramref name="folder"/>, a path below the account's root with slashes, empty for the root.</summary>
    public async Task<IReadOnlyList<NextcloudEntry>> ListFolderAsync(string accountId, string folder, CancellationToken cancellationToken)
    {
        var address = FileAddress(accountId, folder, isFolder: true);
        var listed = Uri.UnescapeDataString(address.AbsolutePath).TrimEnd('/') + "/";
        var entries = new List<NextcloudEntry>();
        foreach (var (href, properties) in await PropFindAsync(address, $"the folder /{folder}", cancellationToken).ConfigureAwait(false))
        {
            var path = Uri.UnescapeDataString(new Uri(root, href).AbsolutePath).TrimEnd('/');
            if (path.StartsWith(listed, StringComparison.Ordinal) && path[listed.Length..] is { Length: > 0 } name && !name.Contains('/', StringComparison.Ordinal))
            {
                entries.Add(EntryOf(name, properties));
            }
        }

        return entries;
    }

    /// <summary>
    /// Writes the content of the file at <paramref name="path"/> to <paramref name="destination"/>, and stops with an error past
    /// <paramref name="maximumBytes"/>, the size Nextcloud announced for it.
    /// </summary>
    public async Task CopyFileAsync(string accountId, string path, Stream destination, long maximumBytes, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, FileAddress(accountId, path, isFolder: false));
        using var response = await SendAsync(request, $"the file /{path}", HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            var buffer = new byte[CopyBufferBytes];
            var written = 0L;
            while (await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is var read and > 0)
            {
                written += read;
                if (written > maximumBytes)
                {
                    throw new NextcloudException(string.Create(CultureInfo.InvariantCulture, $"Nextcloud sent more than the {maximumBytes} bytes it announced for /{path}."));
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static NextcloudAccount AccountOf(JsonElement data)
    {
        var id = TextOf(data, "id");
        if (id.Length == 0)
        {
            throw new NextcloudException("Nextcloud did not give the identifier of the account.");
        }

        var displayName = TextOf(data, "display-name") is { Length: > 0 } name ? name : TextOf(data, "displayname");
        return new NextcloudAccount(id, displayName, TextOf(data, "email"));
    }

    private static NextcloudEntry EntryOf(string name, XElement properties)
    {
        var isFolder = properties.Element(Dav + "resourcetype")?.Element(Dav + "collection") is not null;
        var length = long.TryParse(Property(properties, "getcontentlength"), NumberStyles.None, CultureInfo.InvariantCulture, out var size) ? size : 0;
        var modified = DateTimeOffset.TryParse(Property(properties, "getlastmodified"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : DateTimeOffset.UnixEpoch;

        // S: shared with the account by another one. M: mounted, such as a group folder or an external storage.
        var permissions = Property(properties, "permissions") ?? string.Empty;
        var isShared = permissions.Contains('S', StringComparison.Ordinal) || permissions.Contains('M', StringComparison.Ordinal);
        return new NextcloudEntry(name, isFolder, isFolder ? 0 : length, modified, isShared);
    }

    private async Task<List<NextcloudCollectionInfo>> ListCollectionsAsync(string accountId, string home, NextcloudCollectionKind kind, CancellationToken cancellationToken)
    {
        var owner = $"principals/users/{accountId}";
        var what = kind == NextcloudCollectionKind.Calendar ? "the calendars" : "the address books";
        var collections = new List<NextcloudCollectionInfo>();
        foreach (var (href, properties) in await PropFindAsync(new Uri(root, home), what, cancellationToken).ConfigureAwait(false))
        {
            var types = properties.Element(Dav + "resourcetype");
            var isKind = types?.Elements().Any(type => string.Equals(type.Name.LocalName, kind == NextcloudCollectionKind.Calendar ? "calendar" : "addressbook", StringComparison.Ordinal)) == true;
            var slug = Uri.UnescapeDataString(href.TrimEnd('/').Split('/')[^1]);
            var principal = (Property(properties, "owner-principal") ?? owner).Trim('/');
            if (!isKind
                || GeneratedCollections.Contains(slug, StringComparer.Ordinal)
                || slug.Contains("_shared_by_", StringComparison.Ordinal)
                || !principal.EndsWith(owner, StringComparison.Ordinal))
            {
                continue;
            }

            var address = new Uri(root, href);
            if (!IsOnServer(address))
            {
                continue;
            }

            var name = Property(properties, "displayname") is { Length: > 0 } shown ? shown : slug;
            var color = kind == NextcloudCollectionKind.Calendar ? Property(properties, "calendar-color") ?? string.Empty : string.Empty;
            collections.Add(new NextcloudCollectionInfo(kind, name, color, address));
        }

        return collections;
    }

    // Each response of a multistatus, with the properties Nextcloud found for it.
    private async Task<List<(string Href, XElement Properties)>> PropFindAsync(Uri address, string what, CancellationToken cancellationToken)
    {
        using var request = Request(PropFind, address);
        request.Headers.Add("Depth", "1");
        request.Content = new StringContent(PropFindBody, Encoding.UTF8, "application/xml");
        using var response = await SendAsync(request, what, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        using var stream = await ReadListingAsync(response, what, cancellationToken).ConfigureAwait(false);
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, Async = true });
            var document = await XDocument.LoadAsync(reader, LoadOptions.None, cancellationToken).ConfigureAwait(false);
            return [.. document.Descendants(Dav + "response")
                .Select(entry => (Href: (string?)entry.Element(Dav + "href") ?? string.Empty, Properties: Found(entry)))
                .Where(entry => entry.Href.Length > 0)];
        }
        catch (Exception exception) when (exception is XmlException or ArgumentOutOfRangeException)
        {
            // .NET's reader throws ArgumentOutOfRangeException instead of XmlException on some invalid bytes in the XML
            // declaration (found by AFL++, fuzz/findings/dav-xml).
            throw new NextcloudException($"Nextcloud answered something other than WebDAV for {what}: {exception.Message}");
        }
    }

    // The answer, read up to the limit, so that a server answering without end cannot exhaust the memory of root.
    private async Task<MemoryStream> ReadListingAsync(HttpResponseMessage response, string what, CancellationToken cancellationToken)
    {
        var tooLarge = string.Create(
            CultureInfo.InvariantCulture,
            $"Nextcloud answered more than {maximumListingBytes} bytes for {what}. Raise Tidhold:Migration:MaximumListingBytes if this Nextcloud is right.");
        if (response.Content.Headers.ContentLength > maximumListingBytes)
        {
            throw new NextcloudException(tooLarge);
        }

        var listing = new MemoryStream();
        var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            var buffer = new byte[CopyBufferBytes];
            while (await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is var read and > 0)
            {
                if (listing.Length + read > maximumListingBytes)
                {
                    await listing.DisposeAsync().ConfigureAwait(false);
                    throw new NextcloudException(tooLarge);
                }

                await listing.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }

        listing.Position = 0;
        return listing;
    }

    // The app password goes with every call: an address Nextcloud names is followed only on the same server, below its DAV.
    private bool IsOnServer(Uri address) =>
        string.Equals(address.Scheme, root.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(address.Host, root.Host, StringComparison.OrdinalIgnoreCase)
        && address.Port == root.Port
        && address.AbsolutePath.StartsWith($"{root.AbsolutePath}remote.php/dav/", StringComparison.Ordinal);

    // The properties of the propstat answered 200. The others are those the resource does not have.
    private static XElement Found(XElement response) =>
        new(Dav + "prop", response.Elements(Dav + "propstat")
            .Where(propstat => ((string?)propstat.Element(Dav + "status") ?? string.Empty).Contains(" 200 ", StringComparison.Ordinal))
            .SelectMany(propstat => propstat.Element(Dav + "prop")?.Elements() ?? []));

    private Uri FileAddress(string accountId, string path, bool isFolder)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString);
        var relative = $"remote.php/dav/files/{Uri.EscapeDataString(accountId)}/{string.Join('/', segments)}";
        return new Uri(root, isFolder && !relative.EndsWith('/') ? $"{relative}/" : relative);
    }

    private HttpRequestMessage Request(HttpMethod method, Uri address)
    {
        var request = new HttpRequestMessage(method, address);
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{server.UserName}:{server.Password}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string what, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        var response = await http.SendAsync(request, completion, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        var status = (int)response.StatusCode;
        response.Dispose();
        throw new NextcloudException(status switch
        {
            (int)HttpStatusCode.Unauthorized =>
                $"Nextcloud refused the sign-in of {server.UserName}. Create an app password in Nextcloud, under Personal settings, Security, and give that one.",
            >= 300 and < 400 => string.Create(CultureInfo.InvariantCulture, $"Nextcloud answered {status} for {what}: it sends elsewhere. Give the address it sends to."),
            _ => string.Create(CultureInfo.InvariantCulture, $"Nextcloud answered {status} for {what}."),
        });
    }

    private static string? Property(XElement properties, string localName) =>
        (string?)properties.Elements().FirstOrDefault(property => string.Equals(property.Name.LocalName, localName, StringComparison.Ordinal));

    private static string TextOf(JsonElement data, string property) =>
        data.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
}
