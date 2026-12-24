using System.Net;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class SessionTests
{
    private const string UserName = "alice";
    private const string NewPassword = "another long passphrase";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignOutEverywhere_WhenAnotherSessionIsOpen_EndsItToo()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync(UserName);
        using var phone = await SignedInSessionAsync(factory);
        using var laptop = await SignedInSessionAsync(factory);

        using var response = await laptop.PostAsync("/api/account/sign-out-everywhere", body: null, Token);
        var phoneState = await phone.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        phoneState.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task SignOutEverywhere_WhenSessionsAreCheckedRarely_EndsTheOtherSessionAtOnce()
    {
        // Someone who fears an intrusion must not leave the intruder's session open until its next check.
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:05:00" });
        await factory.CreateUserAsync(UserName);
        using var intruder = await SignedInSessionAsync(factory);
        using var owner = await SignedInSessionAsync(factory);

        using var response = await owner.PostAsync("/api/account/sign-out-everywhere", body: null, Token);
        var intruderState = await intruder.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        intruderState.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordIsCorrect_ReplacesItAndKeepsThisSession()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);

        using var response = await session.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword = NewPassword }, Token);
        var state = await session.GetStateAsync(Token);
        using var other = await ApiSession.StartAsync(factory, Token);
        using var withOld = await other.SignInAsync(UserName, AccountSeeder.Password, Token);
        using var withNew = await other.SignInAsync(UserName, NewPassword, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        state.GetProperty("user").GetProperty("userName").GetString().Should().Be(UserName);
        withOld.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        withNew.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ChangePassword_WhenAnotherSessionIsOpen_EndsIt()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync(UserName);
        using var phone = await SignedInSessionAsync(factory);
        using var laptop = await SignedInSessionAsync(factory);

        (await laptop.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword = NewPassword }, Token)).Dispose();
        var phoneState = await phone.GetStateAsync(Token);

        phoneState.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordIsWrong_RefusesIt()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);

        using var response = await session.PostAsync("/api/account/password", new { currentPassword = "wrong password here", newPassword = NewPassword }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Account_WhenSignedIn_ReturnsTheProfile()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync(UserName, isAdministrator: true);
        using var session = await SignedInSessionAsync(factory);

        using var response = await session.Client.GetAsync(new Uri("/api/account", UriKind.Relative), Token);
        var profile = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token)).RootElement;

        profile.GetProperty("userName").GetString().Should().Be(UserName);
        profile.GetProperty("displayName").GetString().Should().Be(UserName);
        profile.GetProperty("isAdministrator").GetBoolean().Should().BeTrue();
    }

    // Sessions are checked on every request here, so the test does not wait for the default interval.
    private static TidholdServerFactory CreateFactory() =>
        new(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" });

    private static async Task<ApiSession> SignedInSessionAsync(TidholdServerFactory factory)
    {
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        return session;
    }
}
