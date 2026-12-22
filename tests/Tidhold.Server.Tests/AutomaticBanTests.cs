using System.Net;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Access;
using Tidhold.Server.Activity;
using Tidhold.Server.Blocking;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>An address locked out again and again goes to the block list on its own (ADR 0039).</summary>
public sealed class AutomaticBanTests
{
    private const string ProxyAddress = "192.0.2.10";
    private const string Attacker = "203.0.113.9";
    private const string OtherAttacker = "198.51.100.7";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignIn_WhenAnAddressIsLockedOutTheSetNumberOfTimes_BansIt()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock);

        await LockOutRepeatedlyAsync(factory, clock, Attacker);
        var entry = await WaitForBanAsync(factory, $"{Attacker}/32");
        using var health = await GetHealthFromAsync(factory, Attacker);

        entry.IsAutomatic.Should().BeTrue();
        entry.Lockouts.Should().Be(2);
        entry.ExpiresAt.Should().Be(entry.CreatedAt + TimeSpan.FromDays(30));
        health.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SignIn_WhenTheClientIsBehindAKnownProxy_BansTheForwardedAddressAndNeverTheProxy()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock, new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress });

        await LockOutRepeatedlyAsync(factory, clock, ProxyAddress, forwardedFor: Attacker);
        await WaitForBanAsync(factory, $"{Attacker}/32");

        (await BansAsync(factory)).Select(ban => ban.Network).Should().Equal($"{Attacker}/32");
    }

    [Theory]
    [InlineData(ProxyAddress, null)]
    [InlineData("127.0.0.1", null)]
    [InlineData("::1", null)]
    [InlineData("127.0.0.1", Attacker)]
    public async Task SignIn_WhenTheAddressIsTheProxyOrTheLoopback_NeverBansIt(string address, string? forwardedFor)
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock, new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress });

        // With forwarded headers from loopback, a proxy on the same host is not declared. Banning loopback would then shut
        // every visitor out, and the administrators too, for the whole ban (ADR 0039).
        await LockOutRepeatedlyAsync(factory, clock, address, forwardedFor);
        await LockOutRepeatedlyAsync(factory, clock, OtherAttacker);
        await WaitForBanAsync(factory, $"{OtherAttacker}/32");

        (await BansAsync(factory)).Select(ban => ban.Network).Should().Equal($"{OtherAttacker}/32");
    }

    [Theory]
    [InlineData(nameof(AllowedNetworkList.Administration))]
    [InlineData(nameof(AllowedNetworkList.SignedInArea))]
    public async Task SignIn_WhenTheForwardedAddressIsInsideAnAllowedNetwork_NeverBansIt(string listName)
    {
        var list = Enum.Parse<AllowedNetworkList>(listName);
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock, new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress });
        await AllowAsync(factory, list, "203.0.113.0/24");

        // The session first reads its state from the proxy's own address, which a signed-in area list must let in.
        await AllowAsync(factory, list, ProxyAddress);

        await LockOutRepeatedlyAsync(factory, clock, ProxyAddress, forwardedFor: Attacker);

        // An address outside a signed-in area list cannot even try to sign in. Its lockouts are reported directly, after the
        // others, so that once it is banned the reports before it are known to have been handled.
        var reports = factory.Services.GetRequiredService<LockoutReports>();
        reports.Report(new LockoutNotice("192.0.2.77", IPAddress.Parse("192.0.2.77"), "/api/auth/sign-in"));
        reports.Report(new LockoutNotice("192.0.2.77", IPAddress.Parse("192.0.2.77"), "/api/auth/sign-in"));
        await WaitForBanAsync(factory, "192.0.2.77/32");

        (await BansAsync(factory)).Select(ban => ban.Network).Should().Equal("192.0.2.77/32");
    }

    [Fact]
    public async Task SignIn_WhenAutomaticBansAreOff_BansNobody()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock, new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:AutoBan:Enabled"] = "false" });

        await LockOutRepeatedlyAsync(factory, clock, Attacker);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Token);

        (await BansAsync(factory)).Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_WhenTheLockoutsAreFurtherApartThanTheWindow_BansNobody()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock, new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:AutoBan:Window"] = "00:10:00" });

        await FailSignInAsync(factory, Attacker);
        clock.Advance(TimeSpan.FromMinutes(11));
        await FailSignInAsync(factory, Attacker);
        await LockOutRepeatedlyAsync(factory, clock, OtherAttacker);
        await WaitForBanAsync(factory, $"{OtherAttacker}/32");

        (await BansAsync(factory)).Select(ban => ban.Network).Should().Equal($"{OtherAttacker}/32");
    }

    [Fact]
    public async Task Ban_WhenWritten_LogsItAndTellsTheAdministrators()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var factory = CreateFactory(clock);
        var administrator = await factory.CreateUserAsync("root", isAdministrator: true);
        var user = await factory.CreateUserAsync("plain");

        await LockOutRepeatedlyAsync(factory, clock, Attacker);
        await WaitForBanAsync(factory, $"{Attacker}/32");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var entries = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ActivityEntries.AsNoTracking()
                .Where(entry => entry.Kind == ActivityKind.AddressBanned)
                .Select(entry => new { entry.RecipientId, entry.Target })
                .ToListAsync(Token);
            entries.Should().ContainSingle().Which.Should().Be(new { RecipientId = administrator, Target = $"{Attacker}/32" });
            entries.Should().NotContain(entry => entry.RecipientId == user);
        }

        var log = await factory.StopAndReadSecurityLogAsync(Token);

        log.Should().ContainSingle(line => line.Contains("event=address-banned", StringComparison.Ordinal))
            .Which.Should().Contain($"client={Attacker}").And.Contain($"network=\"{Attacker}/32\"").And.Contain("lockouts=\"2\"");
    }

    [Fact]
    public async Task List_WhenABanIsAutomatic_ShowsItAsAutomaticWithItsLockouts()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock);
        await LockOutRepeatedlyAsync(factory, clock, Attacker);
        await WaitForBanAsync(factory, $"{Attacker}/32");
        using var administrator = await AdministratorSession.StartAsync(factory, Token, "10.0.0.5");

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/blocked-networks", UriKind.Relative), Token);
        var entry = (await response.ReadJsonAsync(Token)).EnumerateArray().Single();

        entry.GetProperty("automatic").GetBoolean().Should().BeTrue();
        entry.GetProperty("lockouts").GetInt32().Should().Be(2);
        entry.GetProperty("lockoutWindow").GetString().Should().Be("1.00:00:00");
    }

    [Fact]
    public async Task Purge_WhenAnAutomaticBanHasExpired_RemovesIt()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock, new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:AutoBan:Duration"] = "01:00:00" });
        await LockOutRepeatedlyAsync(factory, clock, Attacker);
        await WaitForBanAsync(factory, $"{Attacker}/32");

        clock.Advance(TimeSpan.FromHours(2));
        var deadline = DateTime.UtcNow + Patience;
        while ((await BansAsync(factory)).Count > 0 && DateTime.UtcNow < deadline)
        {
            clock.Advance(TimeSpan.FromHours(1));
            await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
        }

        (await BansAsync(factory)).Should().BeEmpty();
    }

    [Fact]
    public async Task Ban_WhenTheAutomaticQuotaIsFull_BansNoMoreAndLeavesRoomForAdministrators()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = CreateFactory(clock, Quota(automatic: 1, total: 3));
        await LockOutRepeatedlyAsync(factory, clock, Attacker);
        await WaitForBanAsync(factory, $"{Attacker}/32");

        ReportLockouts(factory, OtherAttacker, 2);
        await WaitUntilAsync(async () => LogContains(factory, "event=automatic-ban-limit-reached") || (await BansAsync(factory)).Count > 1);
        using var administrator = await AdministratorSession.StartAsync(factory, Token, "10.0.0.5");
        using var added = await administrator.PostAsync("/api/admin/blocked-networks", new { network = "192.0.2.0/24", reason = "by hand", duration = (string?)null }, Token);

        (await BansAsync(factory)).Where(ban => ban.IsAutomatic).Select(ban => ban.Network).Should().Equal($"{Attacker}/32");
        LogContains(factory, $"event=automatic-ban-limit-reached client={OtherAttacker}").Should().BeTrue();
        added.IsSuccessStatusCode.Should().BeTrue(await added.Content.ReadAsStringAsync(Token));
    }

    [Theory]
    [InlineData("10000")]
    [InlineData("20000")]
    public void Start_WhenTheAutomaticQuotaLeavesNoRoomForAdministrators_FailsNamingIt(string automatic)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:AutoBan:MaximumEntries"] = automatic });

        var start = () => factory.Services;

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain("Tidhold:AutoBan:MaximumEntries");
    }

    private static Dictionary<string, string> Quota(int automatic, int total) => new(StringComparer.Ordinal)
    {
        ["Tidhold:AutoBan:MaximumEntries"] = automatic.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["Tidhold:BlockList:MaximumEntries"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static void ReportLockouts(TidholdServerFactory factory, string address, int count)
    {
        var reports = factory.Services.GetRequiredService<LockoutReports>();
        for (var lockout = 0; lockout < count; lockout++)
        {
            reports.Report(new LockoutNotice(address, IPAddress.Parse(address), "/api/auth/sign-in"));
        }
    }

    // The security log is written in the background. Shared reading lets the test look while the server still writes.
    private static bool LogContains(TidholdServerFactory factory, string text)
    {
        if (!File.Exists(factory.SecurityLogPath))
        {
            return false;
        }

        using var stream = new FileStream(factory.SecurityLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Contains(text, StringComparison.Ordinal);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
        }

        throw new TimeoutException("The worker did not handle the lockouts in time.");
    }

    private static TidholdServerFactory CreateFactory(FakeTimeProvider clock, Dictionary<string, string>? extra = null)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:SignInProtection:AddressMaxFailures"] = "1",
            ["Tidhold:SignInProtection:AddressLockoutDuration"] = "00:01:00",
            ["Tidhold:AutoBan:LockoutsBeforeBan"] = "2",
        };
        foreach (var (key, value) in extra ?? new Dictionary<string, string>(StringComparer.Ordinal))
        {
            settings[key] = value;
        }

        return new TidholdServerFactory(settings, services => services.AddSingleton<TimeProvider>(clock));
    }

    /// <summary>Fails a sign-in, waits out the lockout it causes, and fails again: two lockouts.</summary>
    private static async Task LockOutRepeatedlyAsync(TidholdServerFactory factory, FakeTimeProvider clock, string address, string? forwardedFor = null)
    {
        await FailSignInAsync(factory, address, forwardedFor);
        clock.Advance(TimeSpan.FromMinutes(5));
        await FailSignInAsync(factory, address, forwardedFor);
    }

    private static async Task FailSignInAsync(TidholdServerFactory factory, string address, string? forwardedFor = null)
    {
        using var session = await ApiSession.StartAsync(factory, Token, address);
        if (forwardedFor is not null)
        {
            session.Client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        }

        using var response = await session.PostAsync("/api/auth/sign-in", new { userName = "nobody", password = "wrong password", rememberMe = false }, Token);
        response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden, "the address is not banned yet");
    }

    private static async Task<BlockedNetwork> WaitForBanAsync(TidholdServerFactory factory, string network)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (DateTime.UtcNow < deadline)
        {
            if ((await BansAsync(factory)).FirstOrDefault(ban => string.Equals(ban.Network, network, StringComparison.Ordinal)) is { } found)
            {
                return found;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
        }

        throw new TimeoutException($"No automatic ban of {network} was written.");
    }

    private static async Task<List<BlockedNetwork>> BansAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().BlockedNetworks.AsNoTracking().ToListAsync(Token);
    }

    private static async Task AllowAsync(TidholdServerFactory factory, AllowedNetworkList list, string network)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        database.AllowedNetworks.Add(new AllowedNetwork { List = list, Network = network, CreatedAt = DateTimeOffset.UtcNow });
        await database.SaveChangesAsync(Token);
        scope.ServiceProvider.GetRequiredService<AllowedNetworkLists>().Invalidate();
    }

    private static async Task<HttpResponseMessage> GetHealthFromAsync(TidholdServerFactory factory, string address)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/health/live", UriKind.Relative));
        request.Headers.Add(TestClientAddressFilter.Header, address);
        return await client.SendAsync(request, Token);
    }
}
