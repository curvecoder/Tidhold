using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class PasskeyTests
{
    private const string UserName = "alice";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Register_WhenAuthenticatorAnswers_AddsThePasskeyWithItsName()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        using var authenticator = new SoftwareAuthenticator();

        using var response = await RegisterAsync(session, authenticator, "Phone");
        using var securityResponse = await session.Client.GetAsync(new Uri("/api/account/security", UriKind.Relative), Token);
        var passkeys = (await securityResponse.ReadJsonAsync(Token)).GetProperty("passkeys");

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        passkeys.GetArrayLength().Should().Be(1);
        passkeys[0].GetProperty("name").GetString().Should().Be("Phone");
        passkeys[0].GetProperty("id").GetString().Should().Be(authenticator.CredentialId);
    }

    [Fact]
    public async Task Register_WhenNameIsLongerThanItsLimit_Answers400()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Passkeys:NameMaximumLength", "5")));
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        using var authenticator = new SoftwareAuthenticator();

        using var response = await RegisterAsync(session, authenticator, "My new phone");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_WhenCredentialIsGarbage_Answers400()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        (await session.PostAsync("/api/account/passkeys/options", body: null, Token)).Dispose();

        using var response = await session.PostAsync("/api/account/passkeys", new { credential = "{\"id\":\"x\"}", name = "Phone", currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_WhenNoOptionsWereAskedFirst_Answers400()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);

        using var response = await session.PostAsync("/api/account/passkeys", new { credential = "{\"id\":\"x\"}", name = "Phone", currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SignIn_WithARegisteredPasskey_OpensASessionWithTwoFactors()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using (var setup = await SignedInSessionAsync(factory))
        {
            (await RegisterAsync(setup, authenticator, "Phone")).Dispose();
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        using var response = await PasskeySignInAsync(session, authenticator);
        var state = await session.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        state.GetProperty("user").GetProperty("userName").GetString().Should().Be(UserName);
        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task SignIn_WhenTheKeyOnlyChecksThatSomeoneTouchedIt_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using (var setup = await SignedInSessionAsync(factory))
        {
            (await RegisterAsync(setup, authenticator, "Key")).Dispose();
        }

        authenticator.VerifiesUser = false;
        using var session = await ApiSession.StartAsync(factory, Token);
        using var response = await PasskeySignInAsync(session, authenticator);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "a found key without a PIN would count as two factors");
    }

    [Fact]
    public async Task Remove_WhenAnotherSessionIsOpen_EndsItAndKeepsThisOne()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Accounts:SessionValidationInterval", "00:00:00")));
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using var session = await SignedInSessionAsync(factory);
        (await RegisterAsync(session, authenticator, "Phone")).Dispose();
        using var lost = await ApiSession.StartAsync(factory, Token);
        (await PasskeySignInAsync(lost, authenticator)).EnsureSuccessStatusCode();
        await session.ConfirmWithPasskeyAsync(authenticator, Token);

        (await session.PostAsync($"/api/account/passkeys/{authenticator.CredentialId}/remove", new { currentPassword = "" }, Token)).EnsureSuccessStatusCode();
        using var fromLost = await lost.Client.GetAsync(new Uri("/api/files/list?path=", UriKind.Relative), Token);
        using var fromHere = await session.Client.GetAsync(new Uri("/api/files/list?path=", UriKind.Relative), Token);

        fromLost.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        fromHere.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SignIn_WhenAccountIsLockedByPasswordGuesses_StillLetsTheOwnerInAndUnlocks()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AccountMaxFailures", "2")));
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using (var setup = await SignedInSessionAsync(factory))
        {
            (await RegisterAsync(setup, authenticator, "Phone")).Dispose();
        }

        using (var attacker = await ApiSession.StartAsync(factory, Token))
        {
            (await attacker.SignInAsync(UserName, "wrong password here", Token)).Dispose();
            (await attacker.SignInAsync(UserName, "wrong password here", Token)).Dispose();
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        using var response = await PasskeySignInAsync(session, authenticator);
        var user = await factory.FindUserAsync(UserName);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        user.LockoutEnd.Should().BeNull("the passkey proves the owner, so the lockout set by someone else is lifted");
        user.ConsecutiveLockouts.Should().Be(0);
    }

    [Fact]
    public async Task SignIn_WhenPasskeyWasRemoved_Answers401AndWritesASecurityEvent()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using (var setup = await SignedInSessionAsync(factory))
        {
            (await RegisterAsync(setup, authenticator, "Phone")).Dispose();
            await setup.ConfirmWithPasskeyAsync(authenticator, Token);
            using var removed = await setup.PostAsync($"/api/account/passkeys/{authenticator.CredentialId}/remove", new { currentPassword = "" }, Token);
            removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        using var response = await PasskeySignInAsync(session, authenticator);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        log.Should().Contain(line => line.Contains("event=passkey-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Remove_WhenPasskeyBelongsToAnotherUser_Answers404()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        await factory.CreateUserAsync("bob");
        using var authenticator = new SoftwareAuthenticator();
        using (var alice = await SignedInSessionAsync(factory))
        {
            (await RegisterAsync(alice, authenticator, "Phone")).Dispose();
        }

        using var bob = await ApiSession.StartAsync(factory, Token);
        (await bob.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
        using var response = await bob.PostAsync($"/api/account/passkeys/{authenticator.CredentialId}/remove", new { currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        var alicePasskeys = await users.GetPasskeysAsync(await factory.FindUserAsync(UserName));
        alicePasskeys.Should().HaveCount(1);
    }

    [Fact]
    public async Task Register_WhenCurrentPasswordIsWrong_Answers400AndAddsNothing()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        using var authenticator = new SoftwareAuthenticator();
        using var optionsResponse = await session.PostAsync("/api/account/passkeys/options", body: null, Token);
        var options = await optionsResponse.ReadJsonAsync(Token);

        using var response = await session.PostAsync(
            "/api/account/passkeys",
            new { credential = authenticator.CreateCredential(options), name = "Phone", currentPassword = "wrong password here" },
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PasskeyCountAsync(factory)).Should().Be(0);
    }

    [Fact]
    public async Task Register_WhenAccountHasAPasskeyAndSessionUsedOnlyThePassword_Answers403()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var first = new SoftwareAuthenticator();
        using (var setup = await SignedInSessionAsync(factory))
        {
            (await RegisterAsync(setup, first, "Phone")).Dispose();
        }

        using var passwordOnly = await SignedInSessionAsync(factory);
        using var response = await passwordOnly.PostAsync("/api/account/passkeys/options", body: null, Token);
        using var registration = await passwordOnly.PostAsync(
            "/api/account/passkeys", new { credential = "{\"id\":\"x\"}", name = "Thief's key", currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        registration.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PasskeyCountAsync(factory)).Should().Be(1);
    }

    [Fact]
    public async Task Remove_WhenThePasskeyWasNotGivenAgain_Answers403AndKeepsIt()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using var session = await SignedInSessionAsync(factory);
        (await RegisterAsync(session, authenticator, "Phone")).Dispose();

        using var response = await session.PostAsync($"/api/account/passkeys/{authenticator.CredentialId}/remove", new { currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PasskeyCountAsync(factory)).Should().Be(1);
    }

    [Fact]
    public async Task Remove_WhenItWasTheLastFactor_TheSessionNoLongerCountsAsTwoFactors()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using var session = await SignedInSessionAsync(factory);
        (await RegisterAsync(session, authenticator, "Phone")).Dispose();
        await session.ConfirmWithPasskeyAsync(authenticator, Token);

        (await session.PostAsync($"/api/account/passkeys/{authenticator.CredentialId}/remove", new { currentPassword = "" }, Token)).EnsureSuccessStatusCode();
        var state = await session.GetStateAsync(Token);

        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Remove_WhenSessionUsedOnlyThePassword_Answers403()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var authenticator = new SoftwareAuthenticator();
        using (var setup = await SignedInSessionAsync(factory))
        {
            (await RegisterAsync(setup, authenticator, "Phone")).Dispose();
        }

        using var passwordOnly = await SignedInSessionAsync(factory);
        using var response = await passwordOnly.PostAsync($"/api/account/passkeys/{authenticator.CredentialId}/remove", new { currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PasskeyCountAsync(factory)).Should().Be(1);
    }

    [Fact]
    public async Task Register_WhenItSucceeds_MarksTheSessionAsUsingTwoFactors()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        using var authenticator = new SoftwareAuthenticator();

        (await RegisterAsync(session, authenticator, "Phone")).Dispose();
        var state = await session.GetStateAsync(Token);

        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData("/api/account/passkeys/options")]
    [InlineData("/api/auth/passkey/options")]
    public async Task Options_WhenIssued_KeepTheChallengeInACookieWithTheSecureNameAndFlags(string path)
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);

        using var response = await session.PostAsync(path, body: null, Token);
        var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        cookies.Should().NotBeEmpty("Identity keeps the passkey challenge in a cookie until the browser answers");
        cookies.Should().AllSatisfy(cookie =>
        {
            cookie.Should().StartWith("__Host-tidhold-");
            cookie.ToLowerInvariant().Should().Contain("secure").And.Contain("httponly").And.Contain("samesite=strict");
        });
    }

    [Fact]
    public async Task PasskeySignIn_WhenNoSignInWasStarted_AnswersSignInFailed()
    {
        var logs = new CollectingLoggerProvider();
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<ILoggerProvider>(logs));
        var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostAsync("/api/auth/passkey/sign-in", new { credential = "{}", rememberMe = false }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("Passkey sign-in refused after an error", StringComparison.Ordinal),
            "a server fault refused as a failed sign-in must still reach the administrator");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task PasskeySignIn_WhenTheCredentialIsEmpty_AnswersAValidationProblem(string credential)
    {
        using var factory = new TidholdServerFactory();
        var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostAsync("/api/auth/passkey/sign-in", new { credential, rememberMe = false }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, "found by Schemathesis: an empty credential made Identity throw, which answered 500");
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("\"credential\"");
    }

    private static async Task<int> PasskeyCountAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        return (await users.GetPasskeysAsync(await factory.FindUserAsync(UserName))).Count;
    }

    private static async Task<HttpResponseMessage> RegisterAsync(ApiSession session, SoftwareAuthenticator authenticator, string name)
    {
        using var optionsResponse = await session.PostAsync("/api/account/passkeys/options", body: null, Token);
        optionsResponse.EnsureSuccessStatusCode();
        var options = await optionsResponse.ReadJsonAsync(Token);
        return await session.PostAsync(
            "/api/account/passkeys",
            new { credential = authenticator.CreateCredential(options), name, currentPassword = AccountSeeder.Password },
            Token);
    }

    private static async Task<HttpResponseMessage> PasskeySignInAsync(ApiSession session, SoftwareAuthenticator authenticator)
    {
        using var optionsResponse = await session.PostAsync("/api/auth/passkey/options", body: null, Token);
        optionsResponse.EnsureSuccessStatusCode();
        JsonElement options = await optionsResponse.ReadJsonAsync(Token);
        var response = await session.PostAsync("/api/auth/passkey/sign-in", new { credential = authenticator.GetAssertion(options), rememberMe = false }, Token);
        await session.GetStateAsync(Token);
        return response;
    }

    private static async Task<ApiSession> SignedInSessionAsync(TidholdServerFactory factory)
    {
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        return session;
    }

    private static Dictionary<string, string> Settings(params (string Key, string Value)[] settings) =>
        settings.ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal);
}
