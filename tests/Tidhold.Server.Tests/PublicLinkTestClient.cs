using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Tidhold.Server.Tests;

/// <summary>Calls of the public link tests: the owner's API and an anonymous visitor with their own cookies.</summary>
internal static class PublicLinkTestClient
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static HttpClient Visitor(TidholdServerFactory factory, string? clientAddress = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        if (clientAddress is not null)
        {
            client.DefaultRequestHeaders.Add(TestClientAddressFilter.Header, clientAddress);
        }

        return client;
    }

    public static Task<HttpResponseMessage> CreateLinkAsync(this ShareTestSession owner, object body) => owner.Api.PostAsync("/api/links", body, Token);

    public static async Task<string> LinkAsync(this ShareTestSession owner, string path, string? password = null, int? downloadLimit = null, DateTimeOffset? expiresAt = null)
    {
        using var response = await owner.CreateLinkAsync(new { path, password, downloadLimit, expiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddDays(1) });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
    }

    public static Task<JsonElement> LinksAsync(this ShareTestSession owner) => owner.GetJsonAsync("/api/links");

    public static async Task UploadFileAsync(this ShareTestSession owner, string path, byte[] content)
    {
        using var response = await owner.Api.SendContentAsync(HttpMethod.Put, $"/api/files/content?path={Uri.EscapeDataString(path)}", new ByteArrayContent(content), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    public static Task<HttpResponseMessage> OpenAsync(this HttpClient visitor, string token, string? path = null) =>
        visitor.GetAsync(new Uri($"/s/{token}{PathQuery(path)}", UriKind.Relative), Token);

    public static Task<HttpResponseMessage> DownloadAsync(this HttpClient visitor, string token, string? path = null) =>
        visitor.GetAsync(new Uri($"/s/{token}/download{PathQuery(path)}", UriKind.Relative), Token);

    public static Task<HttpResponseMessage> UnlockAsync(this HttpClient visitor, string token, string password) =>
        visitor.PostAsync(new Uri($"/s/{token}/unlock", UriKind.Relative), new FormUrlEncodedContent([new KeyValuePair<string, string>("password", password)]), Token);

    public static Task<string> TextAsync(this HttpResponseMessage response) => response.Content.ReadAsStringAsync(Token);

    private static string PathQuery(string? path) => path is null ? string.Empty : $"?path={Uri.EscapeDataString(path)}";
}
