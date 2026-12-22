using System.Net;
using System.Text;
using System.Xml.Linq;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>CalDAV and CardDAV clients signed in with an app password for calendars and contacts, and their requests (ADR 0045).</summary>
internal static class PimTestClients
{
    public static readonly XNamespace WebDav = "DAV:";
    public static readonly XNamespace CalDav = "urn:ietf:params:xml:ns:caldav";
    public static readonly XNamespace CardDav = "urn:ietf:params:xml:ns:carddav";
    public static readonly XNamespace CalendarServer = "http://calendarserver.org/ns/";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Asks for an app password with the scope given, and returns the answer as it comes.</summary>
    public static Task<HttpResponseMessage> RequestScopedPasswordAsync(ShareTestSession session, string scope, string? folder = null) =>
        session.Api.PostAsync("/api/account/app-passwords", new { name = "Phone", currentPassword = AccountSeeder.Password, folder, scope }, Token);

    /// <summary>A client whose app password opens the calendars and contacts of <paramref name="userName"/>.</summary>
    public static async Task<HttpClient> CalendarDeviceAsync(TidholdServerFactory factory, ShareTestSession session, string userName)
    {
        using var response = await RequestScopedPasswordAsync(session, "calendars");
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.ReadJsonAsync(Token);
        var password = body.GetProperty("password").GetString() ?? string.Empty;

        // Redirects are not followed, so that a test sees the 301 of the well-known addresses as a client does before it
        // asks again with its credentials.
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{password}")));
        return client;
    }

    public static HttpRequestMessage Propfind(string path, string depth, string? body = null) => Xml("PROPFIND", path, depth, body);

    public static HttpRequestMessage Report(string path, string body, string depth = "1") => Xml("REPORT", path, depth, body);

    public static HttpRequestMessage Proppatch(string path, string body) => Xml("PROPPATCH", path, null, body);

    /// <summary>A PUT of an event or a card, with the precondition headers a client sends.</summary>
    public static HttpRequestMessage Put(string path, string text, string? ifMatch = null, bool create = false, string mediaType = "text/calendar")
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = new StringContent(text, Encoding.UTF8, mediaType) };
        if (create)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }

    public static HttpRequestMessage Delete(string path, string? ifMatch = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }

    public static async Task<XDocument> MultistatusAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be((HttpStatusCode)207, await response.Content.ReadAsStringAsync(Token));
        return XDocument.Parse(await response.Content.ReadAsStringAsync(Token));
    }

    /// <summary>The hrefs of the answers of a multistatus, in their order.</summary>
    public static List<string> Hrefs(XDocument document) =>
        [.. document.Root?.Elements(WebDav + "response").Select(entry => entry.Element(WebDav + "href")?.Value ?? string.Empty) ?? []];

    /// <summary>The answer for <paramref name="href"/> in a multistatus.</summary>
    public static XElement ResponseOf(XDocument document, string href) =>
        document.Root?.Elements(WebDav + "response").FirstOrDefault(entry => string.Equals(entry.Element(WebDav + "href")?.Value, href, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"No answer for {href}.");

    /// <summary>A property found (status 200) in one answer. The test fails when the answer does not hold it.</summary>
    public static XElement Found(XElement response, XName property) =>
        response.Elements(WebDav + "propstat")
            .Where(propstat => (propstat.Element(WebDav + "status")?.Value ?? string.Empty).Contains(" 200 ", StringComparison.Ordinal))
            .Select(propstat => propstat.Element(WebDav + "prop")?.Element(property))
            .FirstOrDefault(element => element is not null)
            ?? throw new InvalidOperationException($"The answer holds no {property}: {response}");

    /// <summary>The names of the properties an answer reports as not found (status 404).</summary>
    public static List<XName> Missing(XElement response) =>
        [.. response.Elements(WebDav + "propstat")
            .Where(propstat => (propstat.Element(WebDav + "status")?.Value ?? string.Empty).Contains(" 404 ", StringComparison.Ordinal))
            .SelectMany(propstat => propstat.Element(WebDav + "prop")?.Elements() ?? [])
            .Select(element => element.Name)];

    /// <summary>The address of the first calendar, or address book, the home lists, which the first use created.</summary>
    public static async Task<string> FirstCollectionAsync(HttpClient client, string home)
    {
        using var response = await client.SendAsync(Propfind(home, "1"), Token);
        var hrefs = Hrefs(await MultistatusAsync(response));
        return hrefs.First(href => !string.Equals(href, home, StringComparison.Ordinal));
    }

    public static string Event(string uid, string start = "20261222T100000Z", string end = "20261222T110000Z", params string[] extra) =>
        string.Join("\r\n", ["BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Tests//EN", "BEGIN:VEVENT", $"UID:{uid}", "DTSTAMP:20261220T080000Z", $"DTSTART:{start}", $"DTEND:{end}", "SUMMARY:Test", .. extra, "END:VEVENT", "END:VCALENDAR"]) + "\r\n";

    public static string Task(string uid) =>
        string.Join("\r\n", "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Tests//EN", "BEGIN:VTODO", $"UID:{uid}", "DTSTAMP:20261220T080000Z", "SUMMARY:Buy bread", "END:VTODO", "END:VCALENDAR") + "\r\n";

    public static string Card(string uid, string name, string email = "someone@example.org") =>
        string.Join("\r\n", "BEGIN:VCARD", "VERSION:3.0", $"UID:{uid}", $"FN:{name}", $"N:{name};;;;", $"EMAIL;TYPE=INTERNET:{email}", "END:VCARD") + "\r\n";

    private static HttpRequestMessage Xml(string method, string path, string? depth, string? body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (depth is not null)
        {
            request.Headers.TryAddWithoutValidation("Depth", depth);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/xml");
        }

        return request;
    }
}

/// <summary>A server, an account signed in to it, and a device of that account with a password for calendars and contacts.</summary>
internal sealed class PimTestAccount(TidholdServerFactory factory, ShareTestSession session, HttpClient client) : IDisposable
{
    public TidholdServerFactory Factory { get; } = factory;

    public ShareTestSession Session { get; } = session;

    public HttpClient Client { get; } = client;

    /// <summary>Starts a server with the settings given, and signs <c>ana</c> in on it.</summary>
    public static async Task<PimTestAccount> StartAsync(params (string Key, string Value)[] settings)
    {
        var factory = new TidholdServerFactory(settings.ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal));
        var signedIn = await ShareTestSession.SignInAsync(factory, "ana");
        var device = await PimTestClients.CalendarDeviceAsync(factory, signedIn, "ana");
        return new PimTestAccount(factory, signedIn, device);
    }

    /// <summary>Another account of the same server, with its own device.</summary>
    public async Task<(ShareTestSession Session, HttpClient Client)> AddAccountAsync(string userName)
    {
        var other = await ShareTestSession.SignInAsync(Factory, userName);
        return (other, await PimTestClients.CalendarDeviceAsync(Factory, other, userName));
    }

    public void Dispose()
    {
        Client.Dispose();
        Session.Dispose();
        Factory.Dispose();
    }
}
