using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>What ends the API tokens of an account besides their own revocation (ADR 0041).</summary>
public sealed class ApiTokenRevocationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("sign-out-everywhere")]
    [InlineData("reset-link")]
    [InlineData("administrator-recovery")]
    [InlineData("disable-then-enable")]
    [InlineData("password-change")]
    public async Task AccountProtection_WhenAccountHoldsApiToken_TokenAnswers401(string protection)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var (_, secret) = await bob.Api.CreateTokenAsync(["files:read"]);
        using var client = factory.BearerClient(secret);

        await ProtectAsync(factory, administrator, bob, protection);
        using var response = await client.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // App passwords open the files of the account over WebDAV, so whatever ends API tokens ends them too (ADR 0027).
    [Theory]
    [InlineData("sign-out-everywhere")]
    [InlineData("disable-then-enable")]
    [InlineData("password-change")]
    public async Task AccountProtection_WhenAccountHoldsAppPassword_PasswordAnswers401(string protection)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = await DavTestClients.DeviceAsync(factory, bob, "bob", "Phone");

        await ProtectAsync(factory, administrator, bob, protection);
        using var response = await device.SendAsync(DavTestClients.Propfind("/dav/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static Task ProtectAsync(TidholdServerFactory factory, ApiSession administrator, ShareTestSession bob, string protection) => protection switch
    {
        "sign-out-everywhere" => PostExpectingAsync(bob.Api, "/api/account/sign-out-everywhere", HttpStatusCode.NoContent),
        "reset-link" => ResetWithLinkAsync(factory, administrator, bob.UserId),
        "administrator-recovery" => AdministratorRecoveryTests.ApplyAsync(factory, "bob", makeAdministrator: true),
        "password-change" => ChangePasswordAsync(bob),
        _ => DisableThenEnableAsync(administrator, bob.UserId),
    };

    private static async Task ResetWithLinkAsync(TidholdServerFactory factory, ApiSession administrator, Guid userId)
    {
        await administrator.ReauthenticateAsync(Token);
        using var issued = await administrator.PostAsync($"/api/admin/users/{userId}/reset-link", body: null, Token);
        var link = (await issued.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var set = await visitor.SetPasswordWithLinkAsync(link, $"Reset-{Guid.NewGuid():N}", Token);
        set.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // Someone who learned the password could have made a token or an app password with it: a new password must shut them out.
    private static async Task ChangePasswordAsync(ShareTestSession bob)
    {
        using var response = await bob.Api.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword = $"Changed-{Guid.NewGuid():N}" }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Token));
    }

    private static async Task DisableThenEnableAsync(ApiSession administrator, Guid userId)
    {
        await PostExpectingAsync(administrator, $"/api/admin/users/{userId}/disable", HttpStatusCode.NoContent);
        await PostExpectingAsync(administrator, $"/api/admin/users/{userId}/enable", HttpStatusCode.NoContent);
    }

    private static async Task PostExpectingAsync(ApiSession session, string path, HttpStatusCode expected)
    {
        using var response = await session.PostAsync(path, body: null, Token);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync(Token));
    }
}
