using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Tests;

/// <summary>Settings that weaken a protection, changed only after the password and second factor are typed again (ADR 0037).</summary>
public sealed class SensitiveSettingsTests
{
    private const string Lockout = "Tidhold:SignInProtection:AccountMaxFailures";
    private const string Reauthentication = "/api/admin/reauthentication";
    private const string DisplayNameLength = "Tidhold:Accounts:DisplayNameMaximumLength";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Set_WhenSensitiveAndNotReauthenticated_Answers403AskingForThePassword()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await SetAsync(administrator, Lockout, "50");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
        (await ValueAsync(administrator, Lockout)).Should().Be("5");
    }

    [Theory]
    [InlineData("Tidhold:Accounts:SessionLifetime")]
    [InlineData("Tidhold:Accounts:SessionValidationInterval")]
    [InlineData("Tidhold:BlockList:MaximumEntries")]
    [InlineData("Tidhold:PublicLinks:UnlockMaxFailures")]
    [InlineData("Tidhold:PublicLinks:PasswordMinimumLength")]
    [InlineData("Tidhold:RateLimiting:PermitLimit")]
    public async Task Set_WhenTheSettingIsSensitive_AsksForTheReauthentication(string key)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await SetAsync(administrator, key, "1");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
    }

    [Fact]
    public async Task Reset_WhenSensitiveAndNotReauthenticated_Answers403()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.DeleteAsync($"/api/admin/settings/{Lockout}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Set_WhenReauthenticatedWithPasswordAndCode_StoresTheValue()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var reauthentication = await ReauthenticateAsync(administrator);
        using var response = await SetAsync(administrator, Lockout, "50");

        reauthentication.StatusCode.Should().Be(HttpStatusCode.NoContent, await reauthentication.Content.ReadAsStringAsync(Token));
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Token));
        (await ValueAsync(administrator, Lockout)).Should().Be("50");
    }

    [Fact]
    public async Task Set_WhenThePlainSettingChanges_NeedsNoReauthentication()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await SetAsync(administrator, "Tidhold:Accounts:DisplayNameMaximumLength", "80");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task Reauthenticate_WhenThePasswordIsWrong_RefusesAndLogsAFailedSignIn()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var reauthentication = await ReauthenticateAsync(administrator, password: "not the password");
        using var response = await SetAsync(administrator, Lockout, "50");
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        reauthentication.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        log.Should().Contain(line => line.Contains("event=sign-in-failed", StringComparison.Ordinal) && line.Contains(Reauthentication, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reauthenticate_WhenTheCodeIsWrong_RefusesAndLogsAFailedSecondFactor()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var reauthentication = await ReauthenticateAsync(administrator, code: "000000");
        using var response = await SetAsync(administrator, Lockout, "50");
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        reauthentication.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        log.Should().Contain(line => line.Contains("event=second-factor-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reauthenticate_WhenTheCodeIsMissing_RefusesWithoutAStamp()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var reauthentication = await administrator.PostAsync(Reauthentication, new { password = AccountSeeder.Password }, Token);
        using var response = await SetAsync(administrator, Lockout, "50");

        reauthentication.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Reauthenticate_WhenFailuresReachTheAddressLimit_LocksTheAddressLikeASignIn()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:SignInProtection:AddressMaxFailures"] = "2" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        (await ReauthenticateAsync(administrator, password: "wrong one")).Dispose();
        (await ReauthenticateAsync(administrator, password: "wrong two")).Dispose();
        using var third = await ReauthenticateAsync(administrator);

        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Set_WhenTheReauthenticationIsOlderThanItsLifetime_Answers403()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Settings:ReauthenticationLifetime"] = "00:00:01" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        (await ReauthenticateAsync(administrator)).Dispose();
        await Task.Delay(TimeSpan.FromMilliseconds(1500), Token);
        using var response = await SetAsync(administrator, Lockout, "50");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Set_WhenAnotherSessionOfTheSameAdministratorReauthenticated_Answers403()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var other = await ApiSession.StartAsync(factory, Token);
        (await other.SignInAsync(AdministratorSession.UserName, AccountSeeder.Password, Token)).Dispose();
        (await other.PostAsync("/api/auth/sign-in/second-factor", new { code = CodeOf(administrator), rememberMe = false }, Token)).Dispose();
        await other.GetStateAsync(Token);

        (await ReauthenticateAsync(administrator)).Dispose();
        using var response = await SetAsync(other, Lockout, "50");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
    }

    [Fact]
    public async Task Set_WhenASensitiveSettingChanges_WritesWhoAndBothValuesToTheSecurityLog()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        (await ReauthenticateAsync(administrator)).Dispose();
        (await SetAsync(administrator, Lockout, "50")).Dispose();
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        log.Should().ContainSingle(line => line.Contains("event=setting-changed", StringComparison.Ordinal))
            .Which.Should().Contain($"by=\"{AdministratorSession.UserName}\"").And.Contain($"key=\"{Lockout}\"").And.Contain("old=\"5\"").And.Contain("new=\"50\"");
    }

    [Fact]
    public async Task Set_WhenASensitiveSettingChanges_TellsTheOtherAdministratorsOnly()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var other = await factory.CreateUserAsync("second", isAdministrator: true);
        var user = await factory.CreateUserAsync("plain");

        (await ReauthenticateAsync(administrator)).Dispose();
        (await SetAsync(administrator, Lockout, "50")).Dispose();

        var entries = await SettingEntriesAsync(factory);
        entries.Should().ContainSingle().Which.Should().Be((other, Lockout));
        entries.Should().NotContain(entry => entry.RecipientId == user);
    }

    [Fact]
    public async Task Set_WhenAPlainSettingChanges_TellsNobody()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await factory.CreateUserAsync("second", isAdministrator: true);

        (await SetAsync(administrator, DisplayNameLength, "80")).Dispose();

        (await SettingEntriesAsync(factory)).Should().BeEmpty();
    }

    [Fact]
    public async Task Set_WhenAPlainSettingChanges_WritesItToTheSecurityLog()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        (await SetAsync(administrator, DisplayNameLength, "80")).Dispose();
        (await administrator.DeleteAsync($"/api/admin/settings/{DisplayNameLength}", Token)).Dispose();
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        log.Where(line => line.Contains("event=setting-changed", StringComparison.Ordinal)).Should().HaveCount(2)
            .And.AllSatisfy(line => line.Should().Contain($"key=\"{DisplayNameLength}\""));
    }

    [Fact]
    public async Task Set_WhenTrashRetentionIsShortened_Answers403WithoutReauthentication()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await SetAsync(administrator, "Tidhold:Trash:RetentionDays", "1");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ValueAsync(administrator, "Tidhold:Trash:RetentionDays")).Should().Be("30");
    }

    [Fact]
    public async Task ReportAsync_WhenTheClientHasGone_StillTellsTheOtherAdministrators()
    {
        using var factory = new TidholdServerFactory();
        var actor = await factory.CreateUserAsync("first", isAdministrator: true);
        var other = await factory.CreateUserAsync("second", isAdministrator: true);
        using var gone = new CancellationTokenSource();
        await gone.CancelAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var context = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            RequestAborted = gone.Token,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor.ToString()), new Claim(ClaimTypes.Name, "first")], "test")),
        };
        var setting = scope.ServiceProvider.GetRequiredService<SettingsCatalog>().Find(Lockout) ?? throw new InvalidOperationException("The catalog has no lockout setting.");

        await scope.ServiceProvider.GetRequiredService<SettingChangeReporter>().ReportAsync(context, setting, "5", "50");

        (await SettingEntriesAsync(factory)).Should().ContainSingle().Which.Should().Be((other, Lockout));
    }

    [Fact]
    public async Task Reauthenticate_WhenThePasswordIsRightButTheCodeWrong_KeepsTheEscalatingLockout()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await SetConsecutiveLockoutsAsync(factory, 2);

        (await ReauthenticateAsync(administrator, code: "000000")).Dispose();

        (await factory.FindUserAsync(AdministratorSession.UserName)).ConsecutiveLockouts.Should().Be(2);
    }

    [Fact]
    public async Task Reauthenticate_WhenPasswordAndCodeAreRight_ClearsTheEscalatingLockout()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await SetConsecutiveLockoutsAsync(factory, 2);

        (await ReauthenticateAsync(administrator)).Dispose();

        (await factory.FindUserAsync(AdministratorSession.UserName)).ConsecutiveLockouts.Should().Be(0);
    }

    [Fact]
    public async Task Reauthenticate_WhenTheAccountUsesAPasskey_AcceptsThePasswordAndThePasskey()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(AdministratorSession.UserName, isAdministrator: true);
        using var administrator = await ApiSession.StartAsync(factory, Token);
        (await administrator.SignInAsync(AdministratorSession.UserName, AccountSeeder.Password, Token)).Dispose();
        using var authenticator = new SoftwareAuthenticator();
        using var creation = await administrator.PostAsync("/api/account/passkeys/options", body: null, Token);
        var creationOptions = await creation.ReadJsonAsync(Token);
        (await administrator.PostAsync("/api/account/passkeys", new { credential = authenticator.CreateCredential(creationOptions), name = "Key", currentPassword = AccountSeeder.Password }, Token)).Dispose();
        await administrator.GetStateAsync(Token);

        using var options = await administrator.PostAsync($"{Reauthentication}/passkey-options", body: null, Token);
        var assertion = authenticator.GetAssertion(await options.ReadJsonAsync(Token));
        using var reauthentication = await administrator.PostAsync(Reauthentication, new { password = AccountSeeder.Password, credential = assertion }, Token);
        using var response = await SetAsync(administrator, Lockout, "50");

        reauthentication.StatusCode.Should().Be(HttpStatusCode.NoContent, await reauthentication.Content.ReadAsStringAsync(Token));
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private static string CodeOf(ApiSession administrator) =>
        TotpCalculator.CodeFor(administrator.AuthenticatorKey ?? throw new InvalidOperationException("The administrator has no authenticator."), DateTimeOffset.UtcNow);

    private static Task<HttpResponseMessage> ReauthenticateAsync(ApiSession administrator, string password = AccountSeeder.Password, string? code = null) =>
        administrator.PostAsync(Reauthentication, new { password, code = code ?? CodeOf(administrator) }, Token);

    private static Task<HttpResponseMessage> SetAsync(ApiSession administrator, string key, string value) =>
        administrator.SendContentAsync(HttpMethod.Put, $"/api/admin/settings/{key}", JsonContent.Create(new { value }), Token);

    private static async Task<string?> ValueAsync(ApiSession administrator, string key)
    {
        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/settings", UriKind.Relative), Token);
        var settings = await response.ReadJsonAsync(Token);
        return settings.EnumerateArray().Single(setting => string.Equals(setting.GetProperty("key").GetString(), key, StringComparison.Ordinal)).GetProperty("value").GetString();
    }

    private static async Task SetConsecutiveLockoutsAsync(TidholdServerFactory factory, int count)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        var user = await users.FindByNameAsync(AdministratorSession.UserName) ?? throw new InvalidOperationException("The administrator was not created.");
        user.ConsecutiveLockouts = count;
        (await users.UpdateAsync(user)).Succeeded.Should().BeTrue();
    }

    private static async Task<List<(Guid RecipientId, string Target)>> SettingEntriesAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var entries = await database.ActivityEntries.Where(entry => entry.Kind == ActivityKind.SettingChanged).Select(entry => new { entry.RecipientId, entry.Target }).ToListAsync(Token);
        return [.. entries.Select(entry => (entry.RecipientId, entry.Target))];
    }
}
