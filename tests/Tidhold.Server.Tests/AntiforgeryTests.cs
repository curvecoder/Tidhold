using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class AntiforgeryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Post_WhenTokenIsMissing_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostWithoutTokenAsync("/api/auth/sign-in", new { userName = "alice", password = AccountSeeder.Password }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_WhenTokenBelongsToAnotherSession_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var attacker = await ApiSession.StartAsync(factory, Token);
        using var victim = await ApiSession.StartAsync(factory, Token);

        using var response = await victim.PostWithTokenAsync("/api/auth/sign-in", new { userName = "alice", password = AccountSeeder.Password }, attacker.AntiforgeryToken, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_WhenTokenWasIssuedBeforeSignIn_IsRefusedAfterIt()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var session = await ApiSession.StartAsync(factory, Token);
        var anonymousToken = session.AntiforgeryToken;
        (await session.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();

        using var response = await session.PostWithTokenAsync("/api/auth/sign-out", body: null, anonymousToken, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
