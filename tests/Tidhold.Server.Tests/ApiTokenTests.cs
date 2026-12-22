using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Tidhold.Server.Tests;

/// <summary>Personal API tokens: created from the account screen, sent as a Bearer header under /api/v1 (ADR 0041).</summary>
public sealed class ApiTokenTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateToken_WhenTheCurrentPasswordIsRight_ShowsTheTokenOnceAndListsItWithoutIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var (id, secret) = await ana.Api.CreateTokenAsync(["files:read", "chat:write"], networks: ["192.168.1.0/24"]);
        using var list = await ana.Api.Client.GetPathAsync(ApiTokenClients.TokensPath);
        var listed = (await list.ReadJsonAsync(Token)).EnumerateArray().ToList();

        secret.Should().MatchRegex("^tdh_[a-z2-7]{16}_[a-z2-7]{52}$");
        listed.Should().ContainSingle();
        listed[0].GetProperty("id").GetGuid().Should().Be(id);
        listed[0].GetProperty("scopes").EnumerateArray().Select(scope => scope.GetString()).Should().Equal("files:read", "chat:write");
        listed[0].GetProperty("networks").EnumerateArray().Select(network => network.GetString()).Should().Equal("192.168.1.0/24");
        listed[0].TryGetProperty("token", out _).Should().BeFalse();
    }

    [Fact]
    public async Task CreateToken_WhenTheCurrentPasswordIsWrong_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.RequestTokenAsync(["files:read"], password: "not the password");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(new[] { "files:delete" }, 30)]
    [InlineData(new string[0], 30)]
    [InlineData(new[] { "files:read" }, 0)]
    [InlineData(new[] { "files:read" }, 366)]
    public async Task CreateToken_WhenTheScopesOrTheExpiryAreNotAllowed_IsRefused(string[] scopes, int expiresInDays)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.RequestTokenAsync(scopes, expiresInDays);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateToken_WhenANetworkIsNotInCidrForm_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.RequestTokenAsync(["files:read"], networks: ["the house"]);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateToken_WhenTheAccountHoldsTheMaximum_IsRefused()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ApiTokens:MaximumPerAccount"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.Api.CreateTokenAsync(["files:read"]);

        using var response = await ana.Api.RequestTokenAsync(["files:read"]);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateToken_WhenTwoRequestsRaceForTheLastPlace_CreatesOnlyOne()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ApiTokens:MaximumPerAccount"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ana.Api.RequestTokenAsync(["files:read"])));
        using var list = await ana.Api.Client.GetPathAsync(ApiTokenClients.TokensPath);
        var listed = (await list.ReadJsonAsync(Token)).GetArrayLength();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).Should().Be(1);
        listed.Should().Be(1);
    }

    [Fact]
    public async Task CreateToken_WhenAUserAsksForTheStatusScope_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.RequestTokenAsync(["status:read"]);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateToken_WhenTheStatusScopeComesWithAnother_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.RequestTokenAsync(["status:read", "files:read"]);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Get_WithATokenOfTheRightScope_ListsTheFiles()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Photos");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        (await response.ReadJsonAsync(Token)).GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("name").GetString()).Should().Contain("Photos");
    }

    [Fact]
    public async Task Post_WithATokenThatMayWrite_CreatesTheFolderWithoutAntiforgeryToken()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:write"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.PostAsync(new Uri("/api/v1/files/folders", UriKind.Relative), System.Net.Http.Json.JsonContent.Create(new { path = "From a script" }), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        (await ana.NamesAsync(string.Empty)).Should().Contain("From a script");
    }

    [Theory]
    [InlineData("/api/v1/files/list?path=", "chat:read")]
    [InlineData("/api/v1/chat/conversations", "files:read")]
    public async Task Get_WithATokenWithoutTheScopeOfTheRoute_IsForbidden(string path, string scope)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync([scope]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/api/v1/account")]
    [InlineData("/api/v1/account/api-tokens")]
    [InlineData("/api/v1/account/app-passwords")]
    [InlineData("/api/v1/admin/users")]
    [InlineData("/api/v1/admin/settings")]
    [InlineData("/api/v1/activity")]
    public async Task Get_WithAnAdministratorTokenOnARouteNotOpenToTokens_IsForbidden(string path)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, secret) = await administrator.CreateTokenAsync(["files:read", "files:write", "shares:read", "chat:read", "chat:write"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Get_WithATokenOutsideTheVersionedApi_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        using var client = factory.BearerClient(secret);

        using var response = await client.GetPathAsync("/api/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Get_WithATokenAndASessionCookie_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/files/list?path=", UriKind.Relative));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secret);

        using var response = await ana.Api.Client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("tdh_aaaaaaaaaaaaaaaa_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("not a token")]
    public async Task Get_WithAnUnknownToken_AnswersUnauthorizedAndLogsTheRejection(string secret)
    {
        var factory = new TidholdServerFactory();
        try
        {
            using var client = factory.BearerClient(secret);

            using var response = await client.GetPathAsync("/api/v1/files/list?path=");

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            response.Headers.WwwAuthenticate.Should().ContainSingle(header => header.Scheme == "Bearer");
            (await factory.StopAndReadSecurityLogAsync(Token)).Should().Contain(line => line.Contains("event=api-token-rejected", StringComparison.Ordinal));
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task Get_WhenTheAddressFailedTooOften_RefusesEvenAValidToken()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:SignInProtection:AddressMaxFailures"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        using var wrong = factory.BearerClient(secret + "x", "198.51.100.7");
        using var right = factory.BearerClient(secret, "198.51.100.7");

        (await wrong.GetPathAsync("/api/v1/files/list?path=")).Dispose();
        (await wrong.GetPathAsync("/api/v1/files/list?path=")).Dispose();
        using var response = await right.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WhenTheTokenExpired_IsUnauthorized()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"], expiresInDays: 1);
        using var client = factory.BearerClient(secret);

        clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));
        using var response = await client.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WhenTheAccountIsDisabled_IsUnauthorized()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        using var client = factory.BearerClient(secret);

        (await administrator.PostAsync($"/api/admin/users/{ana.UserId}/disable", body: null, Token)).Dispose();
        using var response = await client.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("192.168.1.20", HttpStatusCode.OK)]
    [InlineData("203.0.113.9", HttpStatusCode.Unauthorized)]
    public async Task Get_WhenTheTokenHasNetworks_AnswersOnlyFromThem(string clientAddress, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"], networks: ["192.168.1.0/24"]);
        using var client = factory.BearerClient(secret, clientAddress);

        using var response = await client.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Get_AfterTheTokenIsRevoked_IsUnauthorized()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (id, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        using var client = factory.BearerClient(secret);

        using var revoked = await ana.Api.DeleteAsync($"{ApiTokenClients.TokensPath}/{id}", Token);
        using var response = await client.GetPathAsync("/api/v1/files/list?path=");

        revoked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WithAToken_RecordsWhenItWasLastUsed()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.Api.CreateTokenAsync(["files:read"]);
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"], name: "Used");
        using var client = factory.BearerClient(secret);

        (await client.GetPathAsync("/api/v1/files/list?path=")).Dispose();
        using var list = await ana.Api.Client.GetPathAsync(ApiTokenClients.TokensPath);
        var listed = (await list.ReadJsonAsync(Token)).EnumerateArray().ToList();

        listed.Single(token => string.Equals(token.GetProperty("name").GetString(), "Used", StringComparison.Ordinal)).GetProperty("lastUsedAt").ValueKind.Should().Be(System.Text.Json.JsonValueKind.String);
        listed.Single(token => string.Equals(token.GetProperty("name").GetString(), "Script", StringComparison.Ordinal)).GetProperty("lastUsedAt").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }
}
