using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Tidhold.Server.Tests;

/// <summary>API tokens created as the account screen does, and clients that send one as a Bearer header (ADR 0041).</summary>
internal static class ApiTokenClients
{
    public const string TokensPath = "/api/account/api-tokens";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Asks for a token and returns the answer, for the tests that expect a refusal.</summary>
    public static Task<HttpResponseMessage> RequestTokenAsync(
        this ApiSession session, string[] scopes, int expiresInDays = 30, string[]? networks = null, string name = "Script", string password = AccountSeeder.Password) =>
        session.PostAsync(TokensPath, new { name, scopes, expiresInDays, networks = networks ?? [], currentPassword = password }, Token);

    /// <summary>Creates a token and returns its id and the token in clear.</summary>
    public static async Task<(Guid Id, string Secret)> CreateTokenAsync(this ApiSession session, string[] scopes, int expiresInDays = 30, string[]? networks = null, string name = "Script")
    {
        using var response = await session.RequestTokenAsync(scopes, expiresInDays, networks, name);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        var body = await response.ReadJsonAsync(Token);
        return (body.GetProperty("id").GetGuid(), body.GetProperty("token").GetString() ?? string.Empty);
    }

    /// <summary>A client without cookies that sends the token, as a script or Home Assistant does.</summary>
    public static HttpClient BearerClient(this TidholdServerFactory factory, string token, string? clientAddress = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (clientAddress is not null)
        {
            client.DefaultRequestHeaders.Add(TestClientAddressFilter.Header, clientAddress);
        }

        return client;
    }

    public static Task<HttpResponseMessage> GetPathAsync(this HttpClient client, string path) => client.GetAsync(new Uri(path, UriKind.Relative), Token);

    /// <summary>Creates a service account from the administration and returns its id and sign-in name.</summary>
    public static async Task<(Guid Id, string UserName)> CreateServiceAccountAsync(this ApiSession administrator, string displayName)
    {
        using var response = await administrator.PostAsync("/api/admin/service-accounts", new { displayName }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        var summary = await response.ReadJsonAsync(Token);
        return (summary.GetProperty("id").GetGuid(), summary.GetProperty("userName").GetString() ?? string.Empty);
    }

    /// <summary>Asks the administration for a token of the account <paramref name="userId"/>, for the tests that expect a refusal.</summary>
    public static Task<HttpResponseMessage> RequestServiceTokenAsync(this ApiSession administrator, Guid userId, string[] scopes) =>
        administrator.PostAsync($"/api/admin/users/{userId}/api-tokens", new { name = "Home Assistant", scopes, expiresInDays = 30, networks = Array.Empty<string>() }, Token);

    /// <summary>Creates a token of a service account from the administration and returns it in clear.</summary>
    public static async Task<string> CreateServiceTokenAsync(this ApiSession administrator, Guid userId, string[] scopes)
    {
        using var response = await administrator.RequestServiceTokenAsync(userId, scopes);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        return (await response.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
    }
}
