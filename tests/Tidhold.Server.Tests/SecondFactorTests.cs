using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class SecondFactorTests
{
    private const string UserName = "alice";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AuthenticatorKey_WhenRequested_ReturnsAnOtpauthUriWithTheConfiguredIssuer()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Accounts:AuthenticatorIssuer", "Home cloud")));
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);

        using var response = await session.PostAsync("/api/account/authenticator/key", body: null, Token);
        var key = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        key.GetProperty("authenticatorUri").GetString().Should()
            .StartWith("otpauth://totp/Home%20cloud:alice?secret=")
            .And.Contain("&issuer=Home%20cloud");
    }

    [Fact]
    public async Task Enable_WhenCodeIsWrong_Answers400AndLeavesTwoFactorOff()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        (await session.PostAsync("/api/account/authenticator/key", body: null, Token)).Dispose();

        using var response = await session.PostAsync("/api/account/authenticator/enable", new { currentPassword = AccountSeeder.Password, code = "000000" }, Token);
        var user = await factory.FindUserAsync(UserName);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        user.TwoFactorEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Enable_WhenCodeIsRight_ReturnsTheConfiguredNumberOfRecoveryCodesAndMarksTheSession()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Accounts:RecoveryCodeCount", "6")));
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);

        var (_, codes) = await session.EnableAuthenticatorAsync(Token);
        var state = await session.GetStateAsync(Token);

        codes.Should().HaveCount(6).And.OnlyHaveUniqueItems();
        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeTrue("the user has just proved the second factor");
    }

    [Fact]
    public async Task SignIn_WhenTwoFactorIsOn_AsksForTheCodeThenSignsInWithIt()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        string sharedKey;
        using (var setup = await SignedInSessionAsync(factory))
        {
            (sharedKey, _) = await setup.EnableAuthenticatorAsync(Token);
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        using var password = await session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var afterPassword = await session.GetStateAsync(Token);
        using var code = await session.PostAsync(
            "/api/auth/sign-in/second-factor",
            new { code = TotpCalculator.CodeFor(sharedKey, DateTimeOffset.UtcNow), rememberMe = false },
            Token);
        var afterCode = await session.GetStateAsync(Token);

        (await password.ReadJsonAsync(Token)).GetProperty("result").GetString().Should().Be("second-factor-required");
        afterPassword.GetProperty("user").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null, "the password alone opens no session");
        code.StatusCode.Should().Be(HttpStatusCode.OK);
        afterCode.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeTrue();
    }

    // Whoever knew the old password had five more minutes to finish with a code.
    [Fact]
    public async Task SecondFactor_WhenEverySessionWasEndedSinceThePassword_Answers401()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var owner = await SignedInSessionAsync(factory);
        var (sharedKey, _) = await owner.EnableAuthenticatorAsync(Token);
        using var other = await ApiSession.StartAsync(factory, Token);
        (await other.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
            var user = await users.FindByNameAsync(UserName);
            (await users.UpdateSecurityStampAsync(user ?? throw new InvalidOperationException("The account is missing."))).Succeeded.Should().BeTrue();
        }

        using var code = await other.PostAsync(
            "/api/auth/sign-in/second-factor",
            new { code = TotpCalculator.CodeFor(sharedKey, DateTimeOffset.UtcNow), rememberMe = false },
            Token);

        code.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Enable_WhenSentTwiceAtOnce_GivesOneSetOfRecoveryCodes()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        using var key = await session.PostAsync("/api/account/authenticator/key", body: null, Token);
        var sharedKey = (await key.ReadJsonAsync(Token)).GetProperty("sharedKey").GetString() ?? string.Empty;
        var body = new { currentPassword = AccountSeeder.Password, code = TotpCalculator.CodeFor(sharedKey, DateTimeOffset.UtcNow) };

        var answers = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => session.PostAsync("/api/account/authenticator/enable", body, Token)));

        answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).Should().Be(1);
        Array.ForEach(answers, answer => answer.Dispose());
    }

    [Fact]
    public async Task SecondFactor_WhenCodeIsWrong_Answers401AndWritesASecurityEvent()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using (var setup = await SignedInSessionAsync(factory))
        {
            await setup.EnableAuthenticatorAsync(Token);
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        using var response = await session.PostAsync("/api/auth/sign-in/second-factor", new { code = "000000", rememberMe = false }, Token);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        log.Should().Contain(line => line.Contains("event=second-factor-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SecondFactor_WhenCodesAreWrongTooOften_LocksTheAccount()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AccountMaxFailures", "3")));
        await factory.CreateUserAsync(UserName);
        using (var setup = await SignedInSessionAsync(factory))
        {
            await setup.EnableAuthenticatorAsync(Token);
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            (await session.PostAsync("/api/auth/sign-in/second-factor", new { code = "000000", rememberMe = false }, Token)).Dispose();
        }

        var user = await factory.FindUserAsync(UserName);

        user.LockoutEnd.Should().BeAfter(DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task SecondFactor_WhenNoPasswordStepIsPending_Answers401WithoutASecurityEvent()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostAsync("/api/auth/sign-in/second-factor", new { code = "123456", rememberMe = false }, Token);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        log.Should().BeEmpty();
    }

    [Fact]
    public async Task RecoveryCode_WhenUsed_SignsInOnceAndNeverAgain()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        string recoveryCode;
        using (var setup = await SignedInSessionAsync(factory))
        {
            recoveryCode = (await setup.EnableAuthenticatorAsync(Token)).RecoveryCodes[0];
        }

        using var first = await ApiSession.StartAsync(factory, Token);
        (await first.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        using var firstUse = await first.PostAsync("/api/auth/sign-in/recovery-code", new { code = recoveryCode }, Token);
        using var second = await ApiSession.StartAsync(factory, Token);
        (await second.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        using var secondUse = await second.PostAsync("/api/auth/sign-in/recovery-code", new { code = recoveryCode }, Token);

        firstUse.StatusCode.Should().Be(HttpStatusCode.OK);
        secondUse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(";")]
    public async Task RecoveryCode_WhenBlankOnceAllAreUsed_DoesNotSignIn(string code)
    {
        // Identity keeps the codes in one text, which is empty once the last one is used: an empty code would be found in it.
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Accounts:RecoveryCodeCount", "1")));
        await factory.CreateUserAsync(UserName);
        string lastCode;
        using (var setup = await SignedInSessionAsync(factory))
        {
            lastCode = (await setup.EnableAuthenticatorAsync(Token)).RecoveryCodes[0];
        }

        using var owner = await ApiSession.StartAsync(factory, Token);
        (await owner.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        using var used = await owner.PostAsync("/api/auth/sign-in/recovery-code", new { code = lastCode }, Token);
        using var intruder = await ApiSession.StartAsync(factory, Token);
        (await intruder.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();

        using var response = await intruder.PostAsync("/api/auth/sign-in/recovery-code", new { code }, Token);

        used.StatusCode.Should().Be(HttpStatusCode.OK);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Disable_WhenThePasswordGivenAgainIsWrong_IsRefusedAndKeepsTwoFactorOn()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        var (sharedKey, _) = await session.EnableAuthenticatorAsync(Token);

        using var confirmation = await session.PostAsync(
            "/api/account/reauthentication", new { password = "wrong password here", code = TotpCalculator.CodeFor(sharedKey, DateTimeOffset.UtcNow) }, Token);
        using var response = await session.PostAsync("/api/account/authenticator/disable", new { currentPassword = "wrong password here" }, Token);
        var user = await factory.FindUserAsync(UserName);

        confirmation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        user.TwoFactorEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Disable_WhenBothFactorsWereGivenAgain_TurnsTwoFactorOff()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        await session.EnableAuthenticatorAsync(Token);
        await session.ConfirmWithCodeAsync(Token);

        using var response = await session.PostAsync("/api/account/authenticator/disable", new { currentPassword = "" }, Token);
        var user = await factory.FindUserAsync(UserName);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        user.TwoFactorEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task RecoveryCodes_WhenRenewed_ReplaceTheOldOnes()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        string oldCode;
        using (var setup = await SignedInSessionAsync(factory))
        {
            oldCode = (await setup.EnableAuthenticatorAsync(Token)).RecoveryCodes[0];
            await setup.ConfirmWithCodeAsync(Token);
            (await setup.PostAsync("/api/account/recovery-codes", new { currentPassword = "" }, Token)).EnsureSuccessStatusCode();
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        using var response = await session.PostAsync("/api/auth/sign-in/recovery-code", new { code = oldCode }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Security_WhenRead_ShowsTwoFactorStateAndRecoveryCodesLeft()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        var (_, codes) = await session.EnableAuthenticatorAsync(Token);

        using var response = await session.Client.GetAsync(new Uri("/api/account/security", UriKind.Relative), Token);
        var security = await response.ReadJsonAsync(Token);

        security.GetProperty("twoFactorEnabled").GetBoolean().Should().BeTrue();
        security.GetProperty("recoveryCodesLeft").GetInt32().Should().Be(codes.Length);
        security.GetProperty("passkeys").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task SecondFactor_WhenManyWrongCodesArriveTogether_StillLocksTheAccount()
    {
        using var factory = new TidholdServerFactory(Settings(
            ("Tidhold:SignInProtection:AccountMaxFailures", "5"),
            ("Tidhold:SignInProtection:AddressMaxFailures", "1000")));
        await factory.CreateUserAsync(UserName);
        using (var setup = await SignedInSessionAsync(factory))
        {
            await setup.EnableAuthenticatorAsync(Token);
        }

        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            using var response = await session.PostAsync("/api/auth/sign-in/second-factor", new { code = "000000", rememberMe = false }, Token);
        }));
        var user = await factory.FindUserAsync(UserName);

        user.LockoutEnd.Should().BeAfter(DateTimeOffset.UtcNow, "20 wrong codes went through, far more than the 5 that lock the account");
    }

    [Fact]
    public async Task Enable_WhenAuthenticatorIsAlreadyOn_Answers409()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        var (sharedKey, _) = await session.EnableAuthenticatorAsync(Token);

        using var response = await session.PostAsync(
            "/api/account/authenticator/enable",
            new { currentPassword = AccountSeeder.Password, code = TotpCalculator.CodeFor(sharedKey, DateTimeOffset.UtcNow) },
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("/api/account/authenticator/disable")]
    [InlineData("/api/account/recovery-codes")]
    public async Task Change_WhenSessionUsedOnlyThePassword_Answers403(string path)
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using (var setup = await SignedInSessionAsync(factory))
        {
            await setup.EnableAuthenticatorAsync(Token);
        }

        using var passwordOnly = await ApiSession.StartAsync(factory, Token);
        // A session opened while the authenticator was off: signed in with the password alone.
        await SetTwoFactorAsync(factory, enabled: false);
        (await passwordOnly.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        await SetTwoFactorAsync(factory, enabled: true);

        using var response = await passwordOnly.PostAsync(path, new { currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Disable_WhenItSucceeds_TheSessionNoLongerCountsAsTwoFactors()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        await session.EnableAuthenticatorAsync(Token);
        await session.ConfirmWithCodeAsync(Token);

        (await session.PostAsync("/api/account/authenticator/disable", new { currentPassword = "" }, Token)).EnsureSuccessStatusCode();
        var state = await session.GetStateAsync(Token);

        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Session_WhenCheckedAgainstTheAccount_KeepsItsTwoFactorMark()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Accounts:SessionValidationInterval", "00:00:00")));
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        await session.EnableAuthenticatorAsync(Token);

        await session.GetStateAsync(Token);
        var state = await session.GetStateAsync(Token);

        state.GetProperty("user").GetProperty("secondFactorUsed").GetBoolean().Should().BeTrue();
    }

    private static async Task SetTwoFactorAsync(TidholdServerFactory factory, bool enabled)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Data.TidholdUser>>();
        var user = await users.FindByNameAsync(UserName) ?? throw new InvalidOperationException($"The test account {UserName} is missing.");
        (await users.SetTwoFactorEnabledAsync(user, enabled)).Succeeded.Should().BeTrue();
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
