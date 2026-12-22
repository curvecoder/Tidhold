using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class SignInTests
{
    private const string UserName = "alice";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignIn_WhenPasswordIsCorrect_SignsTheUserIn()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var state = await session.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("result").GetString().Should().Be("signed-in");
        state.GetProperty("user").GetProperty("userName").GetString().Should().Be(UserName);
        state.GetProperty("user").GetProperty("isAdministrator").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task SignIn_WhenPasswordIsWrong_AnswersLikeForAnUnknownUser()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        using var wrongPassword = await session.SignInAsync(UserName, "wrong password here", Token);
        using var unknownUser = await session.SignInAsync("nobody", "wrong password here", Token);

        wrongPassword.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknownUser.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Detail(wrongPassword)).Should().Be(await Detail(unknownUser));
    }

    [Fact]
    public async Task SignIn_WhenItFails_WritesOneSecurityEventPerFailure()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        (await session.SignInAsync(UserName, "wrong password here", Token)).Dispose();
        (await session.SignInAsync("nobody", "wrong password here", Token)).Dispose();
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        log.Count(line => line.Contains("event=sign-in-failed", StringComparison.Ordinal)).Should().Be(2, "fail2ban counts every failure");
    }

    [Fact]
    public async Task SignIn_WhenAccountReachedItsFailureLimit_RefusesTheCorrectPasswordWithTheSameAnswer()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AccountMaxFailures", "2")));
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, "wrong password here", Token)).Dispose();
        using var lastFailure = await session.SignInAsync(UserName, "wrong password here", Token);

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Detail(response)).Should().Be(await Detail(lastFailure));
    }

    [Fact]
    public async Task SignIn_WhenAccountIsLockedASecondTime_DoublesTheLockout()
    {
        using var factory = new TidholdServerFactory(Settings(
            ("Tidhold:SignInProtection:AccountMaxFailures", "1"),
            ("Tidhold:SignInProtection:AccountLockoutDuration", "01:00:00")));
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, "wrong password here", Token)).Dispose();
        await UnlockAsync(factory);

        var before = DateTimeOffset.UtcNow;
        (await session.SignInAsync(UserName, "wrong password here", Token)).Dispose();
        var user = await factory.FindUserAsync(UserName);

        user.LockoutEnd.Should().BeCloseTo(before + TimeSpan.FromHours(2), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task SignIn_WhenItSucceeds_ResetsTheLockoutCount()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AccountMaxFailures", "1")));
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, "wrong password here", Token)).Dispose();
        await UnlockAsync(factory);

        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        var user = await factory.FindUserAsync(UserName);

        user.ConsecutiveLockouts.Should().Be(0);
    }

    [Fact]
    public async Task SignIn_WhenAddressReachedItsFailureLimit_Answers429EvenWithTheCorrectPassword()
    {
        using var factory = new TidholdServerFactory(Settings(
            ("Tidhold:SignInProtection:AddressMaxFailures", "2"),
            ("Tidhold:SignInProtection:AddressLockoutDuration", "00:10:00")));
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("nobody", "wrong password here", Token)).Dispose();
        (await session.SignInAsync("nobody2", "wrong password here", Token)).Dispose();

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (response.Headers.RetryAfter?.Delta).Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task SignIn_WhenItSucceeds_SetsAStrictSecureHttpOnlyCookie()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("__Host-tidhold-session=", StringComparison.Ordinal));

        cookie.Should().Contain("secure").And.Contain("httponly").And.Contain("samesite=strict").And.Contain("path=/");
    }

    [Fact]
    public async Task SignOut_WhenSignedIn_EndsTheSession()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();

        using var response = await session.PostAsync("/api/auth/sign-out", body: null, Token);
        var state = await session.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        state.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Account_WhenNotSignedIn_Answers401InsteadOfARedirect()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.Client.GetAsync(new Uri("/api/account", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("Tidhold:SignInProtection:AccountMaxFailures", "0")]
    [InlineData("Tidhold:SignInProtection:AddressMaxFailures", "0")]
    [InlineData("Tidhold:SignInProtection:AccountLockoutDuration", "00:00:00")]
    [InlineData("Tidhold:SignInProtection:AddressLockoutDuration", "00:00:00")]
    [InlineData("Tidhold:SignInProtection:MaximumLockoutDuration", "00:00:01")]
    [InlineData("Tidhold:SignInProtection:TrackedAddresses", "0")]
    [InlineData("Tidhold:Accounts:PasswordMinimumLength", "7")]
    [InlineData("Tidhold:Accounts:SessionLifetime", "00:00:00")]
    [InlineData("Tidhold:Accounts:SessionValidationInterval", "-00:00:01")]
    [InlineData("Tidhold:Accounts:SessionValidationInterval", "00:05:01")]
    [InlineData("Tidhold:Accounts:CookieNamePrefix", "")]
    [InlineData("Tidhold:Accounts:CookieNamePrefix", "bad name;")]
    public void Start_WhenAccountSettingIsInvalid_FailsWithMessageNamingTheSetting(string key, string value)
    {
        using var factory = new TidholdServerFactory(Settings((key, value)));

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain(key);
    }

    private static Dictionary<string, string> Settings(params (string Key, string Value)[] settings) =>
        settings.ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal);

    private static async Task<string?> Detail(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("detail").GetString();

    private static async Task UnlockAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        var user = await users.FindByNameAsync(UserName) ?? throw new InvalidOperationException("Seeded user missing.");
        await users.SetLockoutEndDateAsync(user, null);
    }
}
