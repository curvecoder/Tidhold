using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>A session left open and the password are not enough to change the second factors of an account (ADR 0077).</summary>
public sealed class SecondFactorChangeTests
{
    private const string UserName = "alice";
    private const string Reauthentication = "/api/account/reauthentication";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/api/account/authenticator/disable")]
    [InlineData("/api/account/authenticator/key")]
    [InlineData("/api/account/recovery-codes")]
    [InlineData("/api/account/passkeys/options")]
    public async Task Change_WhenOnlyThePasswordIsGiven_AsksForTheSecondFactor(string path)
    {
        using var factory = new TidholdServerFactory();
        using var session = await WithAuthenticatorAsync(factory);

        using var response = await session.PostAsync(path, new { currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
        (await factory.FindUserAsync(UserName)).TwoFactorEnabled.Should().BeTrue();
    }

    [Theory]
    [InlineData("/api/account/recovery-codes")]
    [InlineData("/api/account/app-passwords")]
    public async Task Change_WhenTheFirstFactorIsAddedDuringThePasswordCheck_IsRefused(string path)
    {
        var hasher = new PausingHasher();
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<IPasswordHasher<TidholdUser>>(provider =>
            hasher.Around(ActivatorUtilities.CreateInstance<PasswordHasher<TidholdUser>>(provider))));
        using var session = await SignedInAsync(factory);
        hasher.During = async () =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
            var user = await users.FindByNameAsync(UserName) ?? throw new InvalidOperationException("The account is missing.");
            (await users.SetTwoFactorEnabledAsync(user, enabled: true)).Succeeded.Should().BeTrue();
        };

        using var response = await session.PostAsync(path, new { currentPassword = AccountSeeder.Password, name = "PC" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Disable_WhenAPasskeyIsLeft_TheSessionStillCountsAsTwoFactors()
    {
        using var factory = new TidholdServerFactory();
        using var session = await SignedInAsync(factory);
        using var authenticator = new SoftwareAuthenticator();
        (await RegisterAsync(session, authenticator)).EnsureSuccessStatusCode();
        await session.ConfirmWithPasskeyAsync(authenticator, Token);
        await session.EnableAuthenticatorAsync(Token);
        await session.ConfirmWithCodeAsync(Token);

        (await session.PostAsync("/api/account/authenticator/disable", new { currentPassword = "" }, Token)).EnsureSuccessStatusCode();
        var state = await session.GetStateAsync(Token);

        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Confirm_WhenRecoveryCodesAreGuessed_LocksTheAddress()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:SignInProtection:AddressMaxFailures"] = "3" });
        using var session = await WithAuthenticatorAsync(factory);
        for (var guess = 0; guess < 3; guess++)
        {
            (await session.PostAsync(Reauthentication, new { password = AccountSeeder.Password, recoveryCode = "AAAAA-BBBBB" }, Token)).Dispose();
        }

        using var response = await session.PostAsync(Reauthentication, new { password = AccountSeeder.Password, recoveryCode = "AAAAA-BBBBB" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Confirm_WhenItSucceeds_ForgetsTheEarlierWrongCodes()
    {
        using var factory = new TidholdServerFactory();
        using var session = await WithAuthenticatorAsync(factory);
        (await session.PostAsync(Reauthentication, new { password = AccountSeeder.Password, code = "000000" }, Token)).Dispose();

        await session.ConfirmWithCodeAsync(Token);

        (await factory.FindUserAsync(UserName)).AccessFailedCount.Should().Be(0);
    }

    [Fact]
    public async Task Disable_WithARecoveryCode_WorksOnceForSomeoneWhoLostThePhone()
    {
        using var factory = new TidholdServerFactory();
        using var session = await SignedInAsync(factory);
        var recoveryCode = (await session.EnableAuthenticatorAsync(Token)).RecoveryCodes[0];

        using var confirmation = await session.PostAsync(Reauthentication, new { password = AccountSeeder.Password, recoveryCode }, Token);
        using var again = await session.PostAsync(Reauthentication, new { password = AccountSeeder.Password, recoveryCode }, Token);
        using var response = await session.PostAsync("/api/account/authenticator/disable", new { currentPassword = "" }, Token);

        confirmation.StatusCode.Should().Be(HttpStatusCode.NoContent);
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest, "a recovery code works once");
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(";")]
    [InlineData("AAAAA-BBBBB")]
    public async Task Confirm_WithAWrongRecoveryCode_IsRefusedAndLogged(string recoveryCode)
    {
        using var factory = new TidholdServerFactory();
        using var session = await WithAuthenticatorAsync(factory);

        using var confirmation = await session.PostAsync(Reauthentication, new { password = AccountSeeder.Password, recoveryCode }, Token);
        using var response = await session.PostAsync("/api/account/authenticator/disable", new { currentPassword = "" }, Token);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        confirmation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        log.Should().Contain(line => line.Contains("event=second-factor-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Confirm_WhenTheAccountHasNoSecondFactor_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var session = await SignedInAsync(factory);

        using var response = await session.PostAsync(Reauthentication, new { password = AccountSeeder.Password }, Token);
        var state = await session.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeFalse("the password alone is not two factors");
    }

    [Fact]
    public async Task Change_WhenTheConfirmationIsOld_AsksForItAgain()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Settings:ReauthenticationLifetime"] = "00:00:00.0010000" });
        using var session = await WithAuthenticatorAsync(factory);
        await session.ConfirmWithCodeAsync(Token);
        await Task.Delay(TimeSpan.FromMilliseconds(20), Token);

        using var response = await session.PostAsync("/api/account/authenticator/disable", new { currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
    }

    // The app is set up in two requests, and the first one renews the session.
    [Fact]
    public async Task Enable_WhenTheAccountHasAPasskey_NeedsOneConfirmationForTheWholeSetUp()
    {
        using var factory = new TidholdServerFactory();
        using var session = await SignedInAsync(factory);
        using var authenticator = new SoftwareAuthenticator();
        (await RegisterAsync(session, authenticator)).EnsureSuccessStatusCode();
        await session.ConfirmWithPasskeyAsync(authenticator, Token);

        var (_, codes) = await session.EnableAuthenticatorAsync(Token);

        codes.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Register_WhenTheFirstPasskeyWasGivenAgain_AddsTheSecondThenAsksAnew()
    {
        using var factory = new TidholdServerFactory();
        using var session = await SignedInAsync(factory);
        using var first = new SoftwareAuthenticator();
        using var second = new SoftwareAuthenticator();
        (await RegisterAsync(session, first)).EnsureSuccessStatusCode();
        await session.ConfirmWithPasskeyAsync(first, Token);

        using var added = await RegisterAsync(session, second, currentPassword: "");
        using var next = await session.PostAsync($"/api/account/passkeys/{first.CredentialId}/remove", new { currentPassword = AccountSeeder.Password }, Token);

        added.StatusCode.Should().Be(HttpStatusCode.Created);
        next.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a new factor starts from a session that has to prove itself again");
        (await next.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
    }

    [Fact]
    public async Task AdministratorConfirmation_WithARecoveryCode_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var session = await SignedInAsync(factory, isAdministrator: true);
        var codes = (await session.EnableAuthenticatorAsync(Token)).RecoveryCodes;

        using var response = await session.PostAsync("/api/admin/reauthentication", new { password = AccountSeeder.Password, recoveryCode = codes[0] }, Token);
        using var security = await session.Client.GetAsync(new Uri("/api/account/security", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await security.ReadJsonAsync(Token)).GetProperty("recoveryCodesLeft").GetInt32().Should().Be(codes.Length, "a code that is not accepted is not spent");
    }

    private static async Task<HttpResponseMessage> RegisterAsync(ApiSession session, SoftwareAuthenticator authenticator, string currentPassword = AccountSeeder.Password)
    {
        using var options = await session.PostAsync("/api/account/passkeys/options", body: null, Token);
        options.EnsureSuccessStatusCode();
        var credential = authenticator.CreateCredential(await options.ReadJsonAsync(Token));
        var response = await session.PostAsync("/api/account/passkeys", new { credential, name = "Key", currentPassword }, Token);
        await session.GetStateAsync(Token);
        return response;
    }

    /// <summary>Does something else at the moment the next password is checked.</summary>
    private sealed class PausingHasher : IPasswordHasher<TidholdUser>
    {
        private IPasswordHasher<TidholdUser>? _inner;

        public Func<Task>? During { get; set; }

        private IPasswordHasher<TidholdUser> Inner => _inner ?? throw new InvalidOperationException("The hasher is not set up.");

        public IPasswordHasher<TidholdUser> Around(IPasswordHasher<TidholdUser> inner)
        {
            _inner = inner;
            return this;
        }

        public string HashPassword(TidholdUser user, string password) => Inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(TidholdUser user, string hashedPassword, string providedPassword)
        {
            if (During is { } during)
            {
                During = null;
                Task.Run(during).GetAwaiter().GetResult();
            }

            return Inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    private static async Task<ApiSession> WithAuthenticatorAsync(TidholdServerFactory factory)
    {
        var session = await SignedInAsync(factory);
        await session.EnableAuthenticatorAsync(Token);
        return session;
    }

    private static async Task<ApiSession> SignedInAsync(TidholdServerFactory factory, bool isAdministrator = false)
    {
        await factory.CreateUserAsync(UserName, isAdministrator: isAdministrator);
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        return session;
    }
}
