using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Tidhold.Server.Tests;

/// <summary>
/// A browser session against the API: keeps its cookies and sends the anti-forgery token the interface would send.
/// Uses https because the session cookies are Secure.
/// </summary>
internal sealed class ApiSession : IDisposable
{
    public const string AntiforgeryHeader = "X-XSRF-TOKEN";

    private readonly HttpClient _client;
    private string? _antiforgeryToken;

    private ApiSession(HttpClient client) => _client = client;

    public HttpClient Client => _client;

    /// <summary>Shared key of the authenticator app turned on in this session, to compute codes as the phone would.</summary>
    public string? AuthenticatorKey { get; set; }

    public static async Task<ApiSession> StartAsync(WebApplicationFactory<Program> factory, CancellationToken cancellationToken, string? clientAddress = null)
    {
        // Following redirects would make the client hold each body in memory before sending it, and no upload could be slow.
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        if (clientAddress is not null)
        {
            client.DefaultRequestHeaders.Add(TestClientAddressFilter.Header, clientAddress);
        }

        var session = new ApiSession(client);
        await session.GetStateAsync(cancellationToken);
        return session;
    }

    /// <summary>Reads the sign-in state and keeps the anti-forgery token it carries, as the interface does after each sign-in change.</summary>
    public async Task<JsonElement> GetStateAsync(CancellationToken cancellationToken)
    {
        using var response = await _client.GetAsync(new Uri("/api/auth/state", UriKind.Relative), cancellationToken);
        response.EnsureSuccessStatusCode();
        var state = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        _antiforgeryToken = state.GetProperty("antiforgeryToken").GetString();
        return state;
    }

    public Task<HttpResponseMessage> PostAsync(string path, object? body, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, path, body, _antiforgeryToken, cancellationToken);

    public Task<HttpResponseMessage> PutAsync(string path, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Put, path, body: null, _antiforgeryToken, cancellationToken);

    public Task<HttpResponseMessage> PutAsync(string path, object body, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Put, path, body, _antiforgeryToken, cancellationToken);

    /// <summary>Sends raw content, as the interface does for an upload.</summary>
    public Task<HttpResponseMessage> SendContentAsync(HttpMethod method, string path, HttpContent content, CancellationToken cancellationToken) =>
        SendContentAsync(method, path, content, cancellationToken, _ => { });

    /// <summary>Sends raw content with headers of the test's choosing, such as the If-Match of the interface's editor.</summary>
    public async Task<HttpResponseMessage> SendContentAsync(
        HttpMethod method, string path, HttpContent content, CancellationToken cancellationToken, Action<System.Net.Http.Headers.HttpRequestHeaders> headers)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        request.Headers.Add("Origin", "https://localhost");
        request.Headers.Add(AntiforgeryHeader, AntiforgeryToken);
        headers(request.Headers);
        return await _client.SendAsync(request, cancellationToken);
    }

    public Task<HttpResponseMessage> DeleteAsync(string path, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Delete, path, body: null, _antiforgeryToken, cancellationToken);

    public Task<HttpResponseMessage> PostWithoutTokenAsync(string path, object? body, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, path, body, antiforgeryToken: null, cancellationToken);

    public Task<HttpResponseMessage> PostWithTokenAsync(string path, object? body, string token, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, path, body, token, cancellationToken);

    public string AntiforgeryToken => _antiforgeryToken ?? throw new InvalidOperationException("The state was never read.");

    /// <summary>Signs in and reads the state again, so the next requests carry a token bound to the signed-in user.</summary>
    public async Task<HttpResponseMessage> SignInAsync(string userName, string password, CancellationToken cancellationToken)
    {
        var response = await PostAsync("/api/auth/sign-in", new { userName, password, rememberMe = false }, cancellationToken);
        await GetStateAsync(cancellationToken);
        return response;
    }

    public void Dispose() => _client.Dispose();

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, string? antiforgeryToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        // Browsers send the page origin with every request that changes state. Passkey checks compare it with the credential.
        request.Headers.Add("Origin", "https://localhost");
        if (antiforgeryToken is not null)
        {
            request.Headers.Add(AntiforgeryHeader, antiforgeryToken);
        }

        return await _client.SendAsync(request, cancellationToken);
    }
}
