using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Tidhold.Server.Tests;

public sealed class AccountLinkTests
{
    private const string NewPassword = "a brand new passphrase";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Invitation_WhenOpened_ShowsWhoItIsFor()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, token) = await administrator.InviteAsync("bob", Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var response = await visitor.PostAsync("/api/auth/link", new { token }, Token);
        var link = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        link.GetProperty("purpose").GetString().Should().Be("invitation");
        link.GetProperty("userName").GetString().Should().Be("bob");
    }

    [Fact]
    public async Task Invitation_WhenPasswordIsSet_LetsTheUserSignInAndCannotBeUsedAgain()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, token) = await administrator.InviteAsync("bob", Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var set = await visitor.SetPasswordWithLinkAsync(token, NewPassword, Token);
        using var signIn = await visitor.SignInAsync("bob", NewPassword, Token);
        using var again = await visitor.SetPasswordWithLinkAsync(token, "yet another passphrase", Token);

        set.StatusCode.Should().Be(HttpStatusCode.NoContent);
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Invitation_WhenPasswordIsTooShort_Answers400AndKeepsTheLink()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, token) = await administrator.InviteAsync("bob", Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var tooShort = await visitor.SetPasswordWithLinkAsync(token, "short", Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);

        tooShort.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        opened.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task InvitedAccount_BeforeThePasswordIsSet_CannotSignIn()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.InviteAsync("bob", Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var response = await visitor.SignInAsync("bob", string.Empty.PadLeft(12, 'x'), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Link_WhenTokenIsUnknown_Answers404AndWritesASecurityEvent()
    {
        var factory = new TidholdServerFactory();
        using (var visitor = await ApiSession.StartAsync(factory, Token))
        {
            using var response = await visitor.PostAsync("/api/auth/link", new { token = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" }, Token);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        var lines = await factory.StopAndReadSecurityLogAsync(Token);

        lines.Should().ContainSingle(line => line.Contains("event=link-token-rejected", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Link_WhenExpired_Answers404()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:InvitationLifetime"] = "1.00:00:00" },
            services => services.AddSingleton<TimeProvider>(clock));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, token) = await administrator.InviteAsync("bob", Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);

        clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));
        using var response = await visitor.SetPasswordWithLinkAsync(token, NewPassword, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ResetLink_WhenUsed_ReplacesThePasswordAndEndsTheOtherSessions()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00",
        });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        using var bob = await ApiSession.StartAsync(factory, Token);
        (await bob.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
        await administrator.ReauthenticateAsync(Token);
        using var issued = await administrator.PostAsync($"/api/admin/users/{bobId}/reset-link", body: null, Token);
        var token = (await issued.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var set = await visitor.SetPasswordWithLinkAsync(token, NewPassword, Token);
        var bobState = await bob.GetStateAsync(Token);
        using var oldPassword = await visitor.SignInAsync("bob", AccountSeeder.Password, Token);
        using var newPassword = await visitor.SignInAsync("bob", NewPassword, Token);

        issued.StatusCode.Should().Be(HttpStatusCode.OK);
        set.StatusCode.Should().Be(HttpStatusCode.NoContent);
        bobState.GetProperty("user").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        oldPassword.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        newPassword.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetLink_WhenANewOneIsIssued_TheOldOneStopsWorking()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        await administrator.ReauthenticateAsync(Token);
        using var first = await administrator.PostAsync($"/api/admin/users/{bobId}/reset-link", body: null, Token);
        var oldToken = (await first.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
        (await administrator.PostAsync($"/api/admin/users/{bobId}/reset-link", body: null, Token)).Dispose();
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var response = await visitor.SetPasswordWithLinkAsync(oldToken, NewPassword, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ResetLink_WhenUsed_KeepsTheSecondFactorRequired()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        using (var bob = await ApiSession.StartAsync(factory, Token))
        {
            (await bob.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
            await bob.EnableAuthenticatorAsync(Token);
        }

        await administrator.ReauthenticateAsync(Token);
        using var issued = await administrator.PostAsync($"/api/admin/users/{bobId}/reset-link", body: null, Token);
        var token = (await issued.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
        using var visitor = await ApiSession.StartAsync(factory, Token);
        (await visitor.SetPasswordWithLinkAsync(token, NewPassword, Token)).Dispose();

        using var signIn = await visitor.SignInAsync("bob", NewPassword, Token);

        (await signIn.ReadJsonAsync(Token)).GetProperty("result").GetString().Should().Be("second-factor-required");
    }
}
