using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Tests;

/// <summary>Settings edited from the administration (ADR 0024).</summary>
public sealed class ServerSettingsTests
{
    private const string PermitLimit = "Tidhold:RateLimiting:PermitLimit";
    private const string Client = "203.0.113.50";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_WhenRead_ShowsEachSettingWithItsDefaultAndWhereItsValueComesFrom()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        var settings = await ListAsync(administrator);

        var permits = settings[PermitLimit];
        permits.GetProperty("defaultValue").GetString().Should().Be("300");
        permits.GetProperty("value").GetString().Should().Be("300");
        permits.GetProperty("source").GetString().Should().Be("default");
        permits.GetProperty("appliesAtOnce").GetBoolean().Should().BeTrue();
        settings["Tidhold:Storage:DataDirectory"].GetProperty("source").GetString().Should().Be("configuration");
        permits.GetProperty("sensitive").GetBoolean().Should().BeTrue();
        permits.GetProperty("locked").GetBoolean().Should().BeFalse();
        settings["Tidhold:ReverseProxy:KnownProxies"].GetProperty("locked").GetBoolean().Should().BeTrue();
        settings["Tidhold:ReverseProxy:KnownProxies"].GetProperty("lockReason").GetString().Should().Be("access");
        settings["Tidhold:Thumbnails:SandboxCommand"].GetProperty("locked").GetBoolean().Should().BeTrue();
        settings["Tidhold:Thumbnails:SandboxCommand"].GetProperty("lockReason").GetString().Should().Be("programs");
        settings["Tidhold:Accounts:DisplayNameMaximumLength"].GetProperty("sensitive").GetBoolean().Should().BeFalse();
        settings["Tidhold:Accounts:DisplayNameMaximumLength"].GetProperty("lockReason").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Set_WhenValid_AppliesAtOnceToTheRequestLimit()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var set = await SetAsync(administrator, PermitLimit, "2");
        await factory.Server.SendFromAsync(Client, "/", cancellationToken: Token);
        await factory.Server.SendFromAsync(Client, "/", cancellationToken: Token);
        var third = await factory.Server.SendFromAsync(Client, "/", cancellationToken: Token);

        set.StatusCode.Should().Be(HttpStatusCode.NoContent);
        third.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        (await ListAsync(administrator))[PermitLimit].GetProperty("source").GetString().Should().Be("administration");
    }

    [Theory]
    [InlineData(PermitLimit, "0", "PermitLimit must be greater than zero")]
    [InlineData("Tidhold:Accounts:SessionValidationInterval", "01:00:00", "SessionValidationInterval cannot be longer than")]
    public async Task Set_WhenTheValueFailsTheStartValidation_Answers400WithItsMessage(string key, string value, string message)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var response = await SetAsync(administrator, key, value);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain(message);
    }

    [Theory]
    [InlineData("Tidhold:RateLimiting:PermitLimit", "many")]
    [InlineData("Tidhold:Trash:PurgeInterval", "soon")]
    public async Task Set_WhenTheValueIsNotOfTheSettingsType_Answers400(string key, string value)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var response = await SetAsync(administrator, key, value);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("Tidhold:ReverseProxy:KnownProxies")]
    [InlineData("Tidhold:Storage:DataDirectory")]
    [InlineData("Tidhold:Thumbnails:SandboxCommand")]
    [InlineData("Tidhold:Previews:LibreOfficePath")]
    [InlineData("Tidhold:Administration:AllowedNetworks")]
    [InlineData("Tidhold:Nothing:Here")]
    [InlineData("Tidhold:Accounts:CookieNamePrefix")]
    [InlineData("Tidhold:Accounts:SetupCodeFile")]
    [InlineData("Tidhold:Passkeys:ServerDomain")]
    [InlineData("Tidhold:RateLimiting:ExemptPaths")]
    [InlineData("Tidhold:RateLimiting:Ipv6PrefixLength")]
    [InlineData("Tidhold:PublicLinks:RobotsTag")]
    [InlineData("Tidhold:Activity:NtfyServer")]
    [InlineData("Tidhold:Settings:ReauthenticationLifetime")]
    [InlineData("Tidhold:Notifications:Ntfy:Url")]
    [InlineData("Tidhold:Notifications:Ntfy:AccessToken")]
    [InlineData("Tidhold:Notifications:Email:Host")]
    [InlineData("Tidhold:Previews:ConvertedExtensions")]
    [InlineData("Tidhold:Thumbnails:Extensions")]
    public async Task Set_WhenTheSettingIsLockedOrUnknown_IsRefusedEvenAfterReauthentication(string key)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var response = await SetAsync(administrator, key, "x");

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Set_WhenTheSettingsFileSetsStoredValuesAside_IsRefusedAndLeavesTheValueInUse()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Settings:IgnoreStored"] = "true" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var response = await SetAsync(administrator, PermitLimit, "1000");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ListAsync(administrator))[PermitLimit].GetProperty("value").GetString().Should().Be("300");
    }

    // Each is right with the value the other had, and wrong with the one it takes.
    [Fact]
    public async Task Set_WhenTwoSettingsThatDependOnEachOtherChangeAtOnce_RefusesOne()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        for (var round = 0; round < 5; round++)
        {
            (await SetAsync(administrator, "Tidhold:PublicLinks:MaximumDropFilesPerLink", "900000")).Dispose();
            (await SetAsync(administrator, "Tidhold:PublicLinks:MaximumDropFiles", "1")).Dispose();

            var answers = await Task.WhenAll(
                SetAsync(administrator, "Tidhold:PublicLinks:MaximumDropFilesPerLink", "1000"),
                SetAsync(administrator, "Tidhold:PublicLinks:MaximumDropFiles", "5000"));

            answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent).Should().Be(1);
            Array.ForEach(answers, answer => answer.Dispose());
        }
    }

    [Fact]
    public async Task Reset_WhenDone_ReturnsToTheDefault()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        (await SetAsync(administrator, PermitLimit, "1000")).Dispose();

        using var reset = await administrator.DeleteAsync($"/api/admin/settings/{PermitLimit}", Token);

        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var permits = (await ListAsync(administrator))[PermitLimit];
        permits.GetProperty("value").GetString().Should().Be("300");
        permits.GetProperty("source").GetString().Should().Be("default");
    }

    [Fact]
    public async Task Reset_WhenTheDefaultDoesNotGoWithAnotherStoredValue_Answers400AndKeepsTheValue()
    {
        const string maximum = "Tidhold:PublicLinks:MaximumDropFilesPerLink";
        const string perDrop = "Tidhold:PublicLinks:MaximumDropFiles";
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        (await SetAsync(administrator, maximum, "900000")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SetAsync(administrator, perDrop, "800000")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var reset = await administrator.DeleteAsync($"/api/admin/settings/{maximum}", Token);

        reset.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await reset.Content.ReadAsStringAsync(Token)).Should().Contain("MaximumDropFilesPerLink must be at least");
        (await ListAsync(administrator))[maximum].GetProperty("value").GetString().Should().Be("900000");
    }

    [Fact]
    public async Task Set_WhenAnotherSettingsClassWouldRefuseTheNextStart_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var response = await SetAsync(administrator, "Tidhold:BlockList:MaximumEntries", "1");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("AutoBan:MaximumEntries");
    }

    [Fact]
    public async Task Set_WhenTheOtherSettingWasChangedSinceTheStart_ComparesWithItsNewValue()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var shortened = await SetAsync(administrator, "Tidhold:BlockList:MaximumEntries", "3000");

        using var response = await SetAsync(administrator, "Tidhold:AutoBan:MaximumEntries", "5000");

        shortened.IsSuccessStatusCode.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, "the server would refuse its next start");
    }

    // "60" is read as sixty days, and a wait of more than 24 days stops the server at its next start.
    [Theory]
    [InlineData("Tidhold:BlockList:PurgeInterval", "60")]
    [InlineData("Tidhold:BlockList:PurgeInterval", "60.00:00:00")]
    [InlineData("Tidhold:Notifications:CheckInterval", "60.00:00:00")]
    [InlineData("Tidhold:Dav:LockTimeout", "30")]
    public async Task Set_WhenADurationIsAPlainNumberOrAWaitOfWeeks_IsRefused(string key, string value)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var refused = await SetAsync(administrator, key, value);
        using var accepted = await SetAsync(administrator, key, "02:00:00");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        accepted.IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task Restart_WhenAsked_StopsTheServerSoThatSystemdStartsItAgain()
    {
        var restarts = new RecordingRestart();
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<IServerRestart>(restarts));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync("/api/admin/restart", body: null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        restarts.Requested.Should().BeTrue();
    }

    [Fact]
    public async Task Settings_WhenAUserAsks_Answers403()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("bob");
        using var bob = await ApiSession.StartAsync(factory, Token);
        (await bob.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();

        using var response = await bob.Client.GetAsync(new Uri("/api/admin/settings", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static Task<HttpResponseMessage> SetAsync(ApiSession administrator, string key, string value) =>
        administrator.SendContentAsync(HttpMethod.Put, $"/api/admin/settings/{key}", JsonContent.Create(new { value }), Token);

    private static async Task<Dictionary<string, JsonElement>> ListAsync(ApiSession administrator)
    {
        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/settings", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync(Token);
        return body.EnumerateArray().ToDictionary(setting => setting.GetProperty("key").GetString() ?? string.Empty, setting => setting.Clone(), StringComparer.Ordinal);
    }

    private sealed class RecordingRestart : IServerRestart
    {
        public bool Requested { get; private set; }

        public int ExitCode => 0;

        public void Request() => Requested = true;
    }
}
