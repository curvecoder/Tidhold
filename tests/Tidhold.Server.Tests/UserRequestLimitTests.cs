using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Network;

namespace Tidhold.Server.Tests;

/// <summary>Requests of signed-in users are counted per account, with the account's own limit when it has one (ADR 0024).</summary>
public sealed class UserRequestLimitTests
{
    private const string Home = "198.51.100.30";
    private const string Office = "198.51.100.40";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TidholdServerFactory CreateFactory() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:RateLimiting:PermitLimit"] = "6",
    });

    [Fact]
    public async Task Requests_WhenTwoUsersShareAnAddress_AreCountedPerAccount()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("bob");
        await factory.CreateUserAsync("carol");
        using var bob = await SignInAsync(factory, "bob");
        using var carol = await SignInAsync(factory, "carol");

        var bobStatuses = await SendAsync(bob, 8);
        var carolStatuses = await SendAsync(carol, 2);

        bobStatuses.Should().Contain(HttpStatusCode.TooManyRequests);
        carolStatuses.Should().AllSatisfy(status => status.Should().Be(HttpStatusCode.OK), "carol has her own count even behind the same address");
    }

    [Fact]
    public async Task Requests_WhenTheAccountHasItsOwnHigherLimit_AreNotRejectedAtTheGlobalOne()
    {
        using var factory = CreateFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token, Office);
        var bobId = await factory.CreateUserAsync("bob");
        using var set = await administrator.SendContentAsync(HttpMethod.Put, $"/api/admin/users/{bobId}/request-limit", JsonContent.Create(new { permits = 30 }), Token);
        using var bob = await SignInAsync(factory, "bob");

        var statuses = await SendAsync(bob, 12);

        set.StatusCode.Should().Be(HttpStatusCode.NoContent);
        statuses.Should().AllSatisfy(status => status.Should().Be(HttpStatusCode.OK));
    }

    [Fact]
    public async Task Synchronisation_WhenItGoesPastItsLimit_LeavesTheBrowserOfTheAccountItsOwn()
    {
        using var factory = CreateSyncFactory(browser: 300, sync: 5);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var computer = await DavTestClients.DeviceAsync(factory, ana, "ana", "PC");

        var refused = await SynchroniseAsync(computer, 8);
        using var page = await ana.Api.Client.GetAsync(new Uri("/api/account/storage", UriKind.Relative), Token);

        refused.Should().Contain(HttpStatusCode.TooManyRequests);
        page.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Synchronisation_WhenPastTheLimitOfABrowser_GoesOn()
    {
        using var factory = CreateSyncFactory(browser: 10, sync: 100);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var computer = await DavTestClients.DeviceAsync(factory, ana, "ana", "PC");

        var statuses = await SynchroniseAsync(computer, 25);

        statuses.Should().AllSatisfy(status => status.Should().Be(HttpStatusCode.OK));
    }

    [Fact]
    public async Task Synchronisation_WhenTheAppPasswordIsWrong_StaysAtTheLimitOfTheAddress()
    {
        using var factory = CreateSyncFactory(browser: 5, sync: 100);
        using var stranger = DavTestClients.Client(factory, "ana", "not-the-password");

        var statuses = await SynchroniseAsync(stranger, 8);

        statuses.Should().Contain(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Synchronisation_WhenABrowserSessionAsksForItsRoutes_KeepsTheLimitOfTheBrowser()
    {
        // With WebDAV off, nothing takes the session away from the request.
        using var factory = CreateSyncFactory(browser: 10, sync: 100, isDavOn: false);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var statuses = await SynchroniseAsync(ana.Api.Client, 25);

        statuses.Should().Contain(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(50, false)]
    public async Task Synchronisation_WhenTheAccountHasItsOwnLimit_IsOnlyHeldBackByALowerOne(int own, bool isHeldBack)
    {
        using var factory = CreateSyncFactory(browser: 20, sync: 100);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var computer = await DavTestClients.DeviceAsync(factory, ana, "ana", "PC");
        factory.Services.GetRequiredService<UserRequestLimits>().Set(ana.UserId, own);

        var statuses = await SynchroniseAsync(computer, 60);

        statuses.Contains(HttpStatusCode.TooManyRequests).Should().Be(isHeldBack);
    }

    [Fact]
    public async Task SetRequestLimit_WhenNotPositive_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (bobId, _) = await administrator.InviteAsync("bob", Token);

        using var response = await administrator.SendContentAsync(HttpMethod.Put, $"/api/admin/users/{bobId}/request-limit", JsonContent.Create(new { permits = 0 }), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UserList_WhenAnAccountHasItsOwnLimit_ShowsIt()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (bobId, _) = await administrator.InviteAsync("bob", Token);
        (await administrator.SendContentAsync(HttpMethod.Put, $"/api/admin/users/{bobId}/request-limit", JsonContent.Create(new { permits = 1000 }), Token)).Dispose();

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        var body = await response.ReadJsonAsync(Token);

        var bob = body.EnumerateArray().Single(user => string.Equals(user.GetProperty("userName").GetString(), "bob", StringComparison.Ordinal));
        bob.GetProperty("requestLimit").GetInt32().Should().Be(1000);
    }

    private static TidholdServerFactory CreateSyncFactory(int browser, int sync, bool isDavOn = true) => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:RateLimiting:PermitLimit"] = browser.ToString(CultureInfo.InvariantCulture),
        ["Tidhold:RateLimiting:SyncPermitLimit"] = sync.ToString(CultureInfo.InvariantCulture),
        ["Tidhold:Dav:Enabled"] = isDavOn ? "true" : "false",
    });

    private static async Task<List<HttpStatusCode>> SynchroniseAsync(HttpClient computer, int count)
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < count; i++)
        {
            using var response = await computer.GetAsync(new Uri("/dav-sync/space", UriKind.Relative), Token);
            statuses.Add(response.StatusCode);
        }

        return statuses;
    }

    private static async Task<ApiSession> SignInAsync(TidholdServerFactory factory, string userName)
    {
        var session = await ApiSession.StartAsync(factory, Token, Home);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        return session;
    }

    private static async Task<List<HttpStatusCode>> SendAsync(ApiSession session, int count)
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < count; i++)
        {
            using var response = await session.Client.GetAsync(new Uri("/api/account/storage", UriKind.Relative), Token);
            statuses.Add(response.StatusCode);
        }

        return statuses;
    }
}
