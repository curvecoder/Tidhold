using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;

namespace Tidhold.Server.Tests;

/// <summary>The one-time link of <c>tidholdctl recover-admin</c>, to take back an administrator account (ADR 0040).</summary>
public sealed class AdministratorRecoveryTests
{
    private const string NewPassword = "a brand new passphrase";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RecoveryRequest_WhenApplied_IssuesALinkThatSetsANewPassword()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("root", isAdministrator: true);

        var (request, token) = await ApplyAsync(factory, "root");
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);
        var details = await opened.ReadJsonAsync(Token);
        using var saved = await visitor.SetPasswordWithLinkAsync(token, NewPassword, Token);
        using var signIn = await visitor.SignInAsync("root", NewPassword, Token);

        File.Exists(request).Should().BeFalse();
        opened.StatusCode.Should().Be(HttpStatusCode.OK);
        details.GetProperty("purpose").GetString().Should().Be("administrator-recovery");
        saved.StatusCode.Should().Be(HttpStatusCode.NoContent, await saved.Content.ReadAsStringAsync(Token));
        (await signIn.ReadJsonAsync(Token)).GetProperty("result").GetString().Should().Be("signed-in");
    }

    [Fact]
    public async Task RecoveryRequest_WhenApplied_RemovesThePasswordSecondFactorsPasskeysAndSessions()
    {
        using var factory = CreateFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var authenticator = new SoftwareAuthenticator();
        await administrator.ConfirmWithCodeAsync(Token);
        (await RegisterPasskeyAsync(administrator, authenticator)).StatusCode.Should().Be(HttpStatusCode.Created);

        await ApplyAsync(factory, AdministratorSession.UserName);
        var state = await administrator.GetStateAsync(Token);
        using var other = await ApiSession.StartAsync(factory, Token);
        using var withOldPassword = await other.SignInAsync(AdministratorSession.UserName, AccountSeeder.Password, Token);
        var user = await factory.FindUserAsync(AdministratorSession.UserName);

        state.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
        withOldPassword.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        user.TwoFactorEnabled.Should().BeFalse();
        (await PasskeysOfAsync(factory, user)).Should().Be(0);
    }

    [Fact]
    public async Task RecoveryRequest_WhenTheAccountIsNotAnAdministrator_RefusesItAndKeepsTheAccount()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("ana");

        var (request, token) = await ApplyAsync(factory, "ana");
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);
        using var signIn = await visitor.SignInAsync("ana", AccountSeeder.Password, Token);

        File.Exists(request + ".refused").Should().BeTrue();
        opened.StatusCode.Should().Be(HttpStatusCode.NotFound);
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RecoveryRequest_WhenTheAccountIsAServiceAccount_RefusesItAndGrantsNothing()
    {
        using var factory = CreateFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, userName) = await administrator.CreateServiceAccountAsync("Home Assistant");

        var (request, _) = await ApplyAsync(factory, userName, makeAdministrator: true);

        File.Exists(request + ".refused").Should().BeTrue();
        (await IsAdministratorAsync(factory, userName)).Should().BeFalse();
    }

    [Fact]
    public async Task RecoveryRequest_WhenAskedToMakeAnAdministrator_GrantsTheRoleAndEnablesTheAccount()
    {
        using var factory = CreateFactory();
        var id = await factory.CreateUserAsync("ana");
        await DisableAsync(factory, id);

        var (request, token) = await ApplyAsync(factory, "ana", makeAdministrator: true);
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);

        File.Exists(request).Should().BeFalse();
        opened.StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.FindUserAsync("ana")).IsDisabled.Should().BeFalse();
        (await IsAdministratorAsync(factory, "ana")).Should().BeTrue();
    }

    [Fact]
    public async Task RecoveryRequest_WhenTheAccountIsUnknown_RefusesItAndLogsWhy()
    {
        var logs = new CollectingLoggerProvider();
        using var factory = CreateFactory(services => services.AddSingleton<ILoggerProvider>(logs));
        _ = factory.Services;

        var (request, _) = await ApplyAsync(factory, "nobody");

        File.Exists(request + ".refused").Should().BeTrue();
        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Error && entry.Message.Contains("nobody", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RecoveryRequest_WhenItHasExpired_RefusesIt()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("root", isAdministrator: true);

        var (request, token) = await ApplyAsync(factory, "root", expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);

        File.Exists(request + ".refused").Should().BeTrue();
        opened.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RecoveryRequest_WhenTheLinkLastsLongerThanTheMaximum_RefusesIt()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("root", isAdministrator: true);

        var (request, token) = await ApplyAsync(factory, "root", expiresAt: DateTimeOffset.UtcNow.AddHours(25));
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);

        File.Exists(request + ".refused").Should().BeTrue();
        opened.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RecoveryRequest_WhenTheFileWasNotWrittenByRoot_RefusesItAndKeepsTheAccount()
    {
        var logs = new CollectingLoggerProvider();
        using var factory = CreateFactory(services =>
        {
            UntrustedRequestFiles.Use(services);
            services.AddSingleton<ILoggerProvider>(logs);
        });
        await factory.CreateUserAsync("ana");

        var (request, _) = await ApplyAsync(factory, "ana", makeAdministrator: true);

        File.Exists(request + ".refused").Should().BeTrue();
        (await IsAdministratorAsync(factory, "ana")).Should().BeFalse();
        (await factory.FindUserAsync("ana")).PasswordHash.Should().NotBeNull();
        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Error && entry.Message.Contains(UntrustedRequestFiles.Reason, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RecoveryRequest_WhenSessionsAreCheckedEveryFiveMinutes_EndsTheAccountSessionsOnTheirFirstRequest()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:05:00" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        await ApplyAsync(factory, AdministratorSession.UserName);
        var recovered = await administrator.GetStateAsync(Token);
        var untouched = await ana.Api.GetStateAsync(Token);

        recovered.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
        untouched.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public async Task RecoveryRequest_WhenAFieldIsMissing_RefusesIt()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("root", isAdministrator: true);
        var request = Path.Combine(factory.DataDirectory, "recover-administrator");
        await File.WriteAllTextAsync(request, "user-name=root\nmake-administrator=false\n", Token);

        await factory.Services.GetRequiredService<AdministratorRecoveryRequest>().ApplyAsync(Token);

        File.Exists(request + ".refused").Should().BeTrue();
    }

    [Fact]
    public async Task RecoveryLink_WhenUsed_WorksOnceLogsItAndTellsTheOtherAdministrators()
    {
        using var factory = CreateFactory();
        var other = await factory.CreateUserAsync("bea", isAdministrator: true);
        await factory.CreateUserAsync("root", isAdministrator: true);

        var (_, token) = await ApplyAsync(factory, "root");
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var first = await visitor.SetPasswordWithLinkAsync(token, NewPassword, Token);
        using var second = await visitor.SetPasswordWithLinkAsync(token, "yet another passphrase", Token);
        var told = await ActivityOfAsync(factory, other);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NotFound);
        told.Should().Equal("root");
        log.Should().ContainSingle(line => line.Contains("event=admin-recovery-requested", StringComparison.Ordinal))
            .Which.Should().Contain("user=\"root\"").And.Contain($"by=\"{ActivityRecorder.ControlToolName}\"");
        log.Should().ContainSingle(line => line.Contains("event=admin-recovery-used", StringComparison.Ordinal))
            .Which.Should().Contain("user=\"root\"");
    }

    private static TidholdServerFactory CreateFactory(Action<IServiceCollection>? configureServices = null) =>
        new(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" }, configureServices);

    /// <summary>Writes the request as tidholdctl does, then has the server read it as at its start.</summary>
    internal static async Task<(string Request, string Token)> ApplyAsync(
        TidholdServerFactory factory, string userName, bool makeAdministrator = false, DateTimeOffset? expiresAt = null)
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var expiry = expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(30);
        var request = Path.Combine(factory.DataDirectory, "recover-administrator");
        await File.WriteAllTextAsync(
            request,
            string.Create(CultureInfo.InvariantCulture, $"user-name={userName}\nmake-administrator={(makeAdministrator ? "true" : "false")}\nexpires-at={expiry:O}\ntoken-hash={Base64Url.EncodeToString(SHA256.HashData(bytes))}\n"),
            Token);
        await factory.Services.GetRequiredService<AdministratorRecoveryRequest>().ApplyAsync(Token);
        return (request, Base64Url.EncodeToString(bytes));
    }

    private static async Task DisableAsync(TidholdServerFactory factory, Guid id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Users.Where(user => user.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.IsDisabled, true), Token);
    }

    private static async Task<bool> IsAdministratorAsync(TidholdServerFactory factory, string userName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        return await users.IsInRoleAsync(await users.FindByNameAsync(userName) ?? throw new InvalidOperationException(userName), AccountRoles.Administrator);
    }

    private static async Task<int> PasskeysOfAsync(TidholdServerFactory factory, TidholdUser user)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>().GetPasskeysAsync(user)).Count;
    }

    private static async Task<HttpResponseMessage> RegisterPasskeyAsync(ApiSession session, SoftwareAuthenticator authenticator)
    {
        using var optionsResponse = await session.PostAsync("/api/account/passkeys/options", body: null, Token);
        optionsResponse.EnsureSuccessStatusCode();
        var options = await optionsResponse.ReadJsonAsync(Token);
        return await session.PostAsync(
            "/api/account/passkeys",
            new { credential = authenticator.CreateCredential(options), name = "Phone", currentPassword = AccountSeeder.Password },
            Token);
    }

    private static async Task<List<string>> ActivityOfAsync(TidholdServerFactory factory, Guid recipient)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ActivityEntries.AsNoTracking()
            .Where(entry => entry.RecipientId == recipient && entry.Kind == ActivityKind.AdministratorRecovered)
            .Select(entry => entry.Target)
            .ToListAsync(Token);
    }
}
