using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>What a stolen session, or a saved recovery code, may try against an account before it locks (ADR 0006, ADR 0037).</summary>
public sealed class AccountGuessingTests
{
    private const string UserName = "ana";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reauthenticate_WhenManyWrongCodesArriveTogether_LocksTheAccount()
    {
        using var factory = new TidholdServerFactory(Settings());
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            using var response = await administrator.PostAsync("/api/admin/reauthentication", new { password = AccountSeeder.Password, code = "000000" }, Token);
        }));
        var user = await factory.FindUserAsync(AdministratorSession.UserName);

        user.LockoutEnd.Should().BeAfter(DateTimeOffset.UtcNow, "12 wrong codes went through, more than the 5 that lock the account");
    }

    [Fact]
    public async Task ChangePassword_WhenManyWrongPasswordsArriveTogether_LocksTheAccount()
    {
        using var factory = new TidholdServerFactory(Settings());
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();

        await Task.WhenAll(Enumerable.Range(0, 12).Select(async attempt =>
        {
            using var response = await session.PostAsync("/api/account/password", new { currentPassword = $"wrong guess {attempt}", newPassword = "a new long password 42" }, Token);
        }));
        var user = await factory.FindUserAsync(UserName);

        user.LockoutEnd.Should().BeAfter(DateTimeOffset.UtcNow, "12 wrong passwords went through, more than the 5 that lock the account");
    }

    [Fact]
    public async Task SecondFactor_WhenWrongCodesGoOnAfterTheLockout_DoesNotMakeItLonger()
    {
        using var factory = new TidholdServerFactory(Settings());
        await factory.CreateUserAsync(UserName);
        using var session = await StartSecondStepAsync(factory);

        for (var attempt = 0; attempt < 8; attempt++)
        {
            (await session.PostAsync("/api/auth/sign-in/second-factor", new { code = "000000", rememberMe = false }, Token)).Dispose();
        }

        var user = await factory.FindUserAsync(UserName);

        user.LockoutEnd.Should().BeAfter(DateTimeOffset.UtcNow);
        user.ConsecutiveLockouts.Should().Be(1);
    }

    [Fact]
    public async Task RecoveryCode_AfterTheAdministratorWasRecovered_NoLongerSignsIn()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(AdministratorSession.UserName, isAdministrator: true);
        using var owner = await ApiSession.StartAsync(factory, Token);
        (await owner.SignInAsync(AdministratorSession.UserName, AccountSeeder.Password, Token)).Dispose();
        var savedCode = (await owner.EnableAuthenticatorAsync(Token)).RecoveryCodes[0];

        // The intruder gave the password just before the owner took the account back, and still has a recovery code.
        using var intruder = await ApiSession.StartAsync(factory, Token);
        (await intruder.SignInAsync(AdministratorSession.UserName, AccountSeeder.Password, Token)).Dispose();
        await AdministratorRecoveryTests.ApplyAsync(factory, AdministratorSession.UserName);

        using var response = await intruder.PostAsync("/api/auth/sign-in/recovery-code", new { code = savedCode }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Register_WithAnEmptyPasskey_Answers400()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        (await session.PostAsync("/api/account/passkeys/options", body: null, Token)).Dispose();

        using var response = await session.PostAsync("/api/account/passkeys", new { credential = "", name = "Phone", currentPassword = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<ApiSession> StartSecondStepAsync(TidholdServerFactory factory)
    {
        using (var setup = await ApiSession.StartAsync(factory, Token))
        {
            (await setup.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
            await setup.EnableAuthenticatorAsync(Token);
        }

        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        return session;
    }

    private static Dictionary<string, string> Settings() => new(StringComparer.Ordinal)
    {
        ["Tidhold:SignInProtection:AccountMaxFailures"] = "5",
        ["Tidhold:SignInProtection:AddressMaxFailures"] = "1000",
    };
}
