using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>WebDAV clients signed in with an app password, and the requests the WebDAV tests send.</summary>
internal static class DavTestClients
{
    public static readonly XNamespace Dav = "DAV:";

    public const string ExclusiveLock =
        "<?xml version=\"1.0\"?><d:lockinfo xmlns:d=\"DAV:\"><d:lockscope><d:exclusive/></d:lockscope><d:locktype><d:write/></d:locktype></d:lockinfo>";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<(Guid Id, string Password)> CreateAppPasswordAsync(ShareTestSession session, string name)
    {
        using var response = await session.Api.PostAsync("/api/account/app-passwords", new { name, currentPassword = AccountSeeder.Password }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.ReadJsonAsync(Token);
        return (body.GetProperty("id").GetGuid(), body.GetProperty("password").GetString() ?? string.Empty);
    }

    /// <summary>Asks for an app password limited to <paramref name="folder"/>, and returns the answer as it comes.</summary>
    public static Task<HttpResponseMessage> RequestFolderPasswordAsync(ShareTestSession session, string name, string? folder) =>
        session.Api.PostAsync("/api/account/app-passwords", new { name, currentPassword = AccountSeeder.Password, folder }, Token);

    /// <summary>A client whose app password opens <paramref name="folder"/> of the account only.</summary>
    public static async Task<HttpClient> FolderDeviceAsync(TidholdServerFactory factory, ShareTestSession session, string userName, string folder)
    {
        using var response = await RequestFolderPasswordAsync(session, "KeePass", folder);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.ReadJsonAsync(Token);
        return Client(factory, userName, body.GetProperty("password").GetString() ?? string.Empty);
    }

    /// <summary>A client with its own app password, as a second device of the same account is.</summary>
    public static async Task<HttpClient> DeviceAsync(TidholdServerFactory factory, ShareTestSession session, string userName, string device)
    {
        var created = await CreateAppPasswordAsync(session, device);
        return Client(factory, userName, created.Password);
    }

    public static HttpClient Client(TidholdServerFactory factory, string userName, string password)
    {
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{password}")));
        return client;
    }

    public static HttpRequestMessage Propfind(string path, string depth)
    {
        var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), path);
        request.Headers.TryAddWithoutValidation("Depth", depth);
        return request;
    }

    public static HttpRequestMessage Transfer(string method, string from, string to, bool? overwrite)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), from);
        request.Headers.TryAddWithoutValidation("Destination", $"http://localhost{to}");
        if (overwrite is { } value)
        {
            request.Headers.TryAddWithoutValidation("Overwrite", value ? "T" : "F");
        }

        return request;
    }

    public static HttpRequestMessage Lock(string path, string? depth = null)
    {
        var request = new HttpRequestMessage(new HttpMethod("LOCK"), path) { Content = new StringContent(ExclusiveLock, Encoding.UTF8, "application/xml") };
        if (depth is not null)
        {
            request.Headers.TryAddWithoutValidation("Depth", depth);
        }

        return request;
    }

    public static HttpRequestMessage Put(string path, byte[] content, string? lockToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = new ByteArrayContent(content) };
        if (lockToken is not null)
        {
            request.Headers.TryAddWithoutValidation("If", $"({lockToken})");
        }

        return request;
    }

    /// <summary>The token of a granted lock, with its angle brackets as the <c>Lock-Token</c> header gives it.</summary>
    public static string LockTokenOf(HttpResponseMessage response) => response.Headers.GetValues("Lock-Token").Single();

    /// <summary>The <c>getetag</c> of each entry of a PROPFIND answer, in its order.</summary>
    public static async Task<List<string>> EntityTagsAsync(HttpResponseMessage response)
    {
        var document = XDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return [.. document.Descendants(Dav + "getetag").Select(tag => tag.Value)];
    }

    public static async Task<List<(string Href, bool IsCollection, string? Length)>> MultistatusAsync(HttpResponseMessage response)
    {
        var document = XDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return [.. document.Descendants(Dav + "response").Select(entry => (
            entry.Element(Dav + "href")?.Value ?? string.Empty,
            entry.Descendants(Dav + "collection").Any(),
            entry.Descendants(Dav + "getcontentlength").FirstOrDefault()?.Value))];
    }
}
