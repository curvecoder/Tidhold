using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Access;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>The networks administration and the signed-in area answer from, set in the administration (ADR 0039).</summary>
public sealed class AllowedNetworksTests
{
    private const string AdministratorAddress = "10.0.0.5";
    private const string ProxyAddress = "192.0.2.10";
    private const string Administration = "/api/admin/allowed-networks/administration";
    private const string SignedInArea = "/api/admin/allowed-networks/signed-in-area";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Administration)]
    [InlineData(SignedInArea)]
    public async Task Put_WhenNotReauthenticated_Answers403AskingForThePassword(string list)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);

        using var response = await administrator.PutAsync(list, new { networks = new[] { "10.0.0.0/8" } }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
    }

    [Theory]
    [InlineData(Administration)]
    [InlineData(SignedInArea)]
    public async Task Put_WhenReauthenticated_StoresTheListAndShowsIt(string list)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.PutAsync(list, new { networks = new[] { "10.0.0.0/8", "2001:db8::/32" } }, Token);
        var view = await ViewAsync(administrator);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Token));
        var shown = string.Equals(list, Administration, StringComparison.Ordinal) ? view.GetProperty("administration") : view.GetProperty("signedInArea");
        shown.EnumerateArray().Select(entry => entry.GetString()).Should().Equal("10.0.0.0/8", "2001:db8::/32");
        view.GetProperty("yourAddress").GetString().Should().Be(AdministratorAddress);
    }

    [Theory]
    [InlineData(Administration)]
    [InlineData(SignedInArea)]
    public async Task Put_WhenTheListLeavesOutTheCallersAddress_Answers409AndKeepsTheList(string list)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.PutAsync(list, new { networks = new[] { "192.168.1.0/24" } }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadJsonAsync(Token)).GetProperty("detail").GetString().Should().Contain(AdministratorAddress);
        (await StoredAsync(factory)).Should().BeEmpty();
    }

    [Fact]
    public async Task Put_WhenTheCallerIsBehindAKnownProxy_ChecksTheForwardedAddress()
    {
        using var factory = new TidholdServerFactory(ProxySettings());
        using var administrator = await AdministratorSession.StartAsync(factory, Token, ProxyAddress);
        administrator.Client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.9");
        await administrator.ReauthenticateAsync(Token);

        using var proxyOnly = await administrator.PutAsync(SignedInArea, new { networks = new[] { "192.0.2.0/24" } }, Token);
        using var client = await administrator.PutAsync(SignedInArea, new { networks = new[] { "203.0.113.0/24" } }, Token);

        proxyOnly.StatusCode.Should().Be(HttpStatusCode.Conflict, "the proxy's address is not the administrator's");
        client.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("not a network")]
    [InlineData("10.0.0.0/33")]
    [InlineData("")]
    public async Task Put_WhenAnEntryIsInvalid_Answers400(string network)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.PutAsync(SignedInArea, new { networks = new[] { "10.0.0.0/8", network } }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_WhenTheListHasMoreEntriesThanAllowed_Answers400()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:AllowedNetworks:MaximumEntries"] = "2" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.PutAsync(SignedInArea, new { networks = new[] { "10.0.0.0/8", "192.168.0.0/16", "172.16.0.0/12" } }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Put_WhenTheSettingsFileNamesAdministrationNetworks_Answers409AndShowsThem()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Administration:AllowedNetworks:0"] = "10.0.0.0/8" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.PutAsync(Administration, new { networks = new[] { "10.0.0.0/16" } }, Token);
        var view = await ViewAsync(administrator);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        view.GetProperty("administrationFromSettingsFile").GetBoolean().Should().BeTrue();
        view.GetProperty("administration").EnumerateArray().Select(entry => entry.GetString()).Should().Equal("10.0.0.0/8");
    }

    [Fact]
    public async Task Administration_WhenTheStoredListLeavesTheClientOut_Answers403()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);
        await administrator.ReauthenticateAsync(Token);
        (await administrator.PutAsync(Administration, new { networks = new[] { "10.0.0.0/8" } }, Token)).Dispose();

        using var inside = await administrator.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        administrator.Client.DefaultRequestHeaders.Remove(TestClientAddressFilter.Header);
        administrator.Client.DefaultRequestHeaders.Add(TestClientAddressFilter.Header, "198.51.100.7");
        using var outside = await administrator.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        inside.StatusCode.Should().Be(HttpStatusCode.OK);
        outside.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/api/auth/state")]
    [InlineData("/")]
    [InlineData("/api/files/list")]
    [InlineData("/dav/")]
    public async Task SignedInArea_WhenTheClientIsOutside_Answers403(string path)
    {
        using var factory = new TidholdServerFactory();
        await RestrictSignedInAreaAsync(factory, "10.0.0.0/8");

        using var response = await GetFromAsync(factory, path, "198.51.100.7");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/health/live", HttpStatusCode.OK)]
    [InlineData("/s/unknown-token", HttpStatusCode.NotFound)]
    public async Task SignedInArea_WhenTheClientIsOutside_StillServesLinkPagesAndHealth(string path, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        await RestrictSignedInAreaAsync(factory, "10.0.0.0/8");

        using var response = await GetFromAsync(factory, path, "198.51.100.7");

        response.StatusCode.Should().Be(expected);
    }

    [Theory]
    [InlineData("127.0.0.1", "/api/account/security", HttpStatusCode.Unauthorized)]
    [InlineData("::1", "/api/account/security", HttpStatusCode.Unauthorized)]
    [InlineData("127.0.0.1", "/", HttpStatusCode.OK)]
    [InlineData("192.0.2.10", "/api/account/security", HttpStatusCode.Unauthorized)]
    [InlineData("192.0.2.11", "/api/account/security", HttpStatusCode.Forbidden)]
    public async Task SignedInArea_WhenTheServerHostProbesLikeTidholdctl_LetsItThrough(string loopback, string path, HttpStatusCode expected)
    {
        using var factory = new TidholdServerFactory();
        await RestrictSignedInAreaAsync(factory, "10.0.0.0/8");

        using var response = await GetFromAsync(factory, path, loopback);

        response.StatusCode.Should().Be(expected, "tidholdctl checks the server from its own host after an update");
    }

    [Theory]
    [InlineData("203.0.113.9", "/api/account/security")]
    [InlineData(null, "/api/files/list")]
    public async Task SignedInArea_WhenLoopbackIsNotAPlainProbeOfTidholdctl_Answers403(string? forwardedFor, string path)
    {
        using var factory = new TidholdServerFactory();
        await RestrictSignedInAreaAsync(factory, "10.0.0.0/8");

        var context = await factory.Server.SendFromAsync("127.0.0.1", path, forwardedFor, Token);

        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden, "a proxy on the same host that is not declared makes every visitor look local");
    }

    [Fact]
    public async Task SignedInArea_WhenAStoredRowNoLongerParses_StaysClosed()
    {
        using var factory = new TidholdServerFactory();
        await RestrictSignedInAreaAsync(factory, "not a network");

        var context = await factory.Server.SendFromAsync("10.0.0.5", "/api/files/list", cancellationToken: Token);

        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden, "a list whose rows cannot be read must not open to everyone");
    }

    [Fact]
    public async Task SignedInArea_WhenTheClientIsBehindAKnownProxy_JudgesTheForwardedAddress()
    {
        using var factory = new TidholdServerFactory(ProxySettings());
        await RestrictSignedInAreaAsync(factory, "203.0.113.0/24");

        var inside = await factory.Server.SendFromAsync(ProxyAddress, "/api/files/list", "203.0.113.9", Token);
        var outside = await factory.Server.SendFromAsync(ProxyAddress, "/api/files/list", "198.51.100.7", Token);

        inside.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized, "a client inside reaches the sign-in check");
        outside.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task Put_WhenTheListChanges_LogsItAndTellsTheOtherAdministrators()
    {
        var factory = new TidholdServerFactory();
        Guid other;
        using (var administrator = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress))
        {
            other = await factory.CreateUserAsync("second", isAdministrator: true);
            await administrator.ReauthenticateAsync(Token);
            (await administrator.PutAsync(SignedInArea, new { networks = new[] { "10.0.0.0/8" } }, Token)).Dispose();
            await using var scope = factory.Services.CreateAsyncScope();
            var entries = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ActivityEntries
                .Where(entry => entry.Kind == ActivityKind.AllowedNetworksChanged)
                .Select(entry => new { entry.RecipientId, entry.Target })
                .ToListAsync(Token);
            entries.Should().ContainSingle().Which.Should().Be(new { RecipientId = other, Target = "signed-in-area" });
        }

        var log = await factory.StopAndReadSecurityLogAsync(Token);

        log.Should().ContainSingle(line => line.Contains("event=allowed-networks-changed", StringComparison.Ordinal))
            .Which.Should().Contain("list=\"signed-in-area\"").And.Contain("old=\"\"").And.Contain("new=\"10.0.0.0/8\"").And.Contain($"by=\"{AdministratorSession.UserName}\"");
    }

    [Fact]
    public async Task ClearRequest_WhenTheFileIsThere_EmptiesTheListsAndRemovesTheFile()
    {
        using var factory = new TidholdServerFactory();
        await RestrictSignedInAreaAsync(factory, "10.0.0.0/8");
        var request = Path.Combine(factory.DataDirectory, "clear-allowed-networks");
        await File.WriteAllTextAsync(request, "signed-in-area\n", Token);

        await factory.Services.GetRequiredService<AllowedNetworksClearRequest>().ApplyAsync(Token);
        using var response = await GetFromAsync(factory, "/api/auth/state", "198.51.100.7");

        File.Exists(request).Should().BeFalse();
        (await StoredAsync(factory)).Should().BeEmpty();
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ClearRequest_WhenTheFileNamesOneList_KeepsTheOther()
    {
        using var factory = new TidholdServerFactory();
        await RestrictSignedInAreaAsync(factory, "10.0.0.0/8");
        await StoreAsync(factory, AllowedNetworkList.Administration, "10.0.0.0/8");
        await File.WriteAllTextAsync(Path.Combine(factory.DataDirectory, "clear-allowed-networks"), "administration\n", Token);

        await factory.Services.GetRequiredService<AllowedNetworksClearRequest>().ApplyAsync(Token);

        (await StoredAsync(factory)).Should().Equal((AllowedNetworkList.SignedInArea, "10.0.0.0/8"));
    }

    [Fact]
    public async Task ClearRequest_WhenTheFileWasNotWrittenByRoot_RefusesItAndKeepsTheLists()
    {
        using var factory = new TidholdServerFactory(configureServices: UntrustedRequestFiles.Use);
        await RestrictSignedInAreaAsync(factory, "10.0.0.0/8");
        var request = Path.Combine(factory.DataDirectory, "clear-allowed-networks");
        await File.WriteAllTextAsync(request, "signed-in-area\n", Token);

        await factory.Services.GetRequiredService<AllowedNetworksClearRequest>().ApplyAsync(Token);

        File.Exists(request).Should().BeFalse();
        File.Exists(request + ".refused").Should().BeTrue();
        (await StoredAsync(factory)).Should().Equal((AllowedNetworkList.SignedInArea, "10.0.0.0/8"));
    }

    private static Dictionary<string, string> ProxySettings() => new(StringComparer.Ordinal) { ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress };

    private static async Task<System.Text.Json.JsonElement> ViewAsync(ApiSession administrator)
    {
        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/allowed-networks", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync(Token);
    }

    private static Task RestrictSignedInAreaAsync(TidholdServerFactory factory, string network) =>
        StoreAsync(factory, AllowedNetworkList.SignedInArea, network);

    private static async Task StoreAsync(TidholdServerFactory factory, AllowedNetworkList list, string network)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        database.AllowedNetworks.Add(new AllowedNetwork { List = list, Network = network, CreatedAt = DateTimeOffset.UtcNow });
        await database.SaveChangesAsync(Token);
        scope.ServiceProvider.GetRequiredService<AllowedNetworkLists>().Invalidate();
    }

    private static async Task<List<(AllowedNetworkList List, string Network)>> StoredAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().AllowedNetworks.AsNoTracking()
            .OrderBy(row => row.List).Select(row => new { row.List, row.Network }).ToListAsync(Token);
        return [.. rows.Select(row => (row.List, row.Network))];
    }

    private static async Task<HttpResponseMessage> GetFromAsync(TidholdServerFactory factory, string path, string address)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Add(TestClientAddressFilter.Header, address);
        return await client.SendAsync(request, Token);
    }
}
