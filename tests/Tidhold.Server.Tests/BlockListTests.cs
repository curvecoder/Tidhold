using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class BlockListTests
{
    private const string AdministratorAddress = "10.0.0.5";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Block_WhenAnAddressIsInside_RefusesItsRequestsAndLetsOthersIn()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);

        using var blocked = await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.0/24", reason = "scanner" }, Token);
        using var inside = await GetHealthFromAsync(factory, "203.0.113.9");
        using var outside = await GetHealthFromAsync(factory, "198.51.100.1");

        blocked.StatusCode.Should().Be(HttpStatusCode.Created);
        inside.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        outside.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Block_WhenTheNetworkContainsTheAdministratorsAddress_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);

        using var response = await administrator.PostAsync("/api/admin/blocked-networks", new { network = "10.0.0.0/8", reason = "oops" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("192.0.2.0/24")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task Block_WhenTheNetworkContainsTheProxyOrTheLoopback_Answers409(string network)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ReverseProxy:KnownProxies:0"] = "192.0.2.10" });
        using var administrator = await StartAdministratorAsync(factory);

        using var response = await administrator.PostAsync("/api/admin/blocked-networks", new { network, reason = "oops" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("not a network")]
    [InlineData("203.0.113.0/33")]
    [InlineData("")]
    public async Task Block_WhenTheNetworkIsInvalid_Answers400(string network)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);

        using var response = await administrator.PostAsync("/api/admin/blocked-networks", new { network, reason = "test" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Block_WhenASingleAddressIsGiven_BlocksThatAddress()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);

        (await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.9", reason = "scanner" }, Token)).Dispose();
        using var inside = await GetHealthFromAsync(factory, "203.0.113.9");
        using var neighbour = await GetHealthFromAsync(factory, "203.0.113.10");

        inside.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        neighbour.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unblock_WhenTheEntryIsRemoved_LetsTheAddressInAgain()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);
        using var blocked = await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.0/24", reason = "scanner" }, Token);
        var id = (await blocked.ReadJsonAsync(Token)).GetProperty("id").GetGuid();

        using var removed = await administrator.DeleteAsync($"/api/admin/blocked-networks/{id}", Token);
        using var response = await GetHealthFromAsync(factory, "203.0.113.9");

        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Block_WhenItsDurationHasPassed_LetsTheAddressIn()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var administrator = await StartAdministratorAsync(factory);

        (await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.0/24", reason = "scanner", duration = "01:00:00" }, Token)).Dispose();
        using var during = await GetHealthFromAsync(factory, "203.0.113.9");
        clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        using var after = await GetHealthFromAsync(factory, "203.0.113.9");

        during.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Block_WhenExpiredEntriesFillTheList_StillAcceptsANewOne()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:BlockList:MaximumEntries"] = "2", ["Tidhold:AutoBan:MaximumEntries"] = "1" },
            services => services.AddSingleton<TimeProvider>(clock));
        using var administrator = await StartAdministratorAsync(factory);
        (await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.1", reason = "a", duration = "00:10:00" }, Token)).Dispose();
        (await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.2", reason = "b", duration = "00:10:00" }, Token)).Dispose();

        clock.Advance(TimeSpan.FromMinutes(11));
        using var response = await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.3", reason = "c" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Block_WhenTheNetworkIsWrittenAsMappedIpv4_BlocksTheIpv4Clients()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);

        using var blocked = await administrator.PostAsync("/api/admin/blocked-networks", new { network = "::ffff:203.0.113.0/120", reason = "scanner" }, Token);
        using var response = await GetHealthFromAsync(factory, "203.0.113.9");

        blocked.StatusCode.Should().Be(HttpStatusCode.Created);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Block_WhenTheDurationIsLongerThanAllowed_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);

        using var response = await administrator.PostAsync(
            "/api/admin/blocked-networks",
            new { network = "203.0.113.0/24", reason = "scanner", duration = "10675199.02:48:05.4775807" },
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Block_WhenStoredBeforeTheFirstRequest_IsLoadedFromTheDatabase()
    {
        using var factory = new TidholdServerFactory();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            database.BlockedNetworks.Add(new BlockedNetwork { Id = Guid.NewGuid(), Network = "203.0.113.0/24", Reason = "kept from a previous run", CreatedAt = DateTimeOffset.UtcNow });
            await database.SaveChangesAsync(Token);
        }

        using var response = await GetHealthFromAsync(factory, "203.0.113.9");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_WhenEntriesExist_ShowsThem()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await StartAdministratorAsync(factory);
        (await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.0/24", reason = "scanner" }, Token)).Dispose();

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/blocked-networks", UriKind.Relative), Token);
        var entry = (await response.ReadJsonAsync(Token)).EnumerateArray().Single();

        entry.GetProperty("network").GetString().Should().Be("203.0.113.0/24");
        entry.GetProperty("reason").GetString().Should().Be("scanner");
    }

    [Fact]
    public async Task Block_WhenARequestIsRefused_WritesASecurityEvent()
    {
        var factory = new TidholdServerFactory();
        using (var administrator = await StartAdministratorAsync(factory))
        {
            (await administrator.PostAsync("/api/admin/blocked-networks", new { network = "203.0.113.0/24", reason = "scanner" }, Token)).Dispose();
            (await GetHealthFromAsync(factory, "203.0.113.9")).Dispose();
        }

        var lines = await factory.StopAndReadSecurityLogAsync(Token);

        lines.Should().ContainSingle(line => line.Contains("event=address-blocked client=203.0.113.9", StringComparison.Ordinal));
    }

    private static async Task<ApiSession> StartAdministratorAsync(TidholdServerFactory factory)
    {
        var session = await AdministratorSession.StartAsync(factory, Token, AdministratorAddress);
        return session;
    }

    private static async Task<HttpResponseMessage> GetHealthFromAsync(TidholdServerFactory factory, string address)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/health/live", UriKind.Relative));
        request.Headers.Add(TestClientAddressFilter.Header, address);
        return await client.SendAsync(request, Token);
    }
}
