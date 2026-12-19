using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Tidhold.Server.Tests;

/// <summary>Attacks found by the security review of lot T2b: parallel guessing, guessing through a stolen session, huge inputs.</summary>
public sealed class SignInHardeningTests
{
    private const string UserName = "alice";
    private const string WrongPassword = "wrong password here";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignIn_WhenManyWrongPasswordsArriveTogether_LetsNoMoreThanTheAddressLimitThrough()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AddressMaxFailures", "5")));
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        var responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => SignInWithoutStateAsync(session, UserName, WrongPassword)));

        responses.Count(status => status == HttpStatusCode.Unauthorized).Should().Be(5);
        responses.Count(status => status == HttpStatusCode.TooManyRequests).Should().Be(25);
    }

    [Fact]
    public async Task SignIn_WhenManyWrongPasswordsArriveTogether_StillLocksTheAccount()
    {
        using var factory = new TidholdServerFactory(Settings(
            ("Tidhold:SignInProtection:AccountMaxFailures", "5"),
            ("Tidhold:SignInProtection:AddressMaxFailures", "1000")));
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => SignInWithoutStateAsync(session, UserName, WrongPassword)));
        var user = await factory.FindUserAsync(UserName);

        user.LockoutEnd.Should().NotBeNull("30 failures went through, far more than the 5 that lock the account");
    }

    [Fact]
    public async Task ChangePassword_WhenAddressReachedItsFailureLimit_Answers429()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AddressMaxFailures", "2")));
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        var wrongChange = new { currentPassword = WrongPassword, newPassword = "a brand new passphrase" };
        (await session.PostAsync("/api/account/password", wrongChange, Token)).Dispose();
        (await session.PostAsync("/api/account/password", wrongChange, Token)).Dispose();

        using var response = await session.PostAsync("/api/account/password", wrongChange, Token);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordIsWrongTooOften_LocksTheAccount()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:SignInProtection:AccountMaxFailures", "2")));
        await factory.CreateUserAsync(UserName);
        using var session = await SignedInSessionAsync(factory);
        var wrongChange = new { currentPassword = WrongPassword, newPassword = "a brand new passphrase" };

        (await session.PostAsync("/api/account/password", wrongChange, Token)).Dispose();
        (await session.PostAsync("/api/account/password", wrongChange, Token)).Dispose();
        var user = await factory.FindUserAsync(UserName);

        user.LockoutEnd.Should().NotBeNull();
    }

    [Theory]
    [InlineData(65, 10)]
    [InlineData(5, 1025)]
    public async Task SignIn_WhenAFieldIsLongerThanItsLimit_Answers400WithoutCheckingThePassword(int userNameLength, int passwordLength)
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostAsync(
            "/api/auth/sign-in",
            new { userName = new string('a', userNameLength), password = new string('a', passwordLength), rememberMe = false },
            Token);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        log.Should().NotContain(line => line.Contains("event=sign-in-failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Setup_WhenDisplayNameIsLongerThanItsLimit_Answers400()
    {
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Accounts:DisplayNameMaximumLength", "10")));
        using var session = await ApiSession.StartAsync(factory, Token);
        var code = (await File.ReadAllTextAsync(Path.Combine(factory.DataDirectory, "setup-code"), Token)).Trim();

        using var response = await session.PostAsync(
            "/api/setup",
            new { setupCode = code, userName = "admin", displayName = "A display name that is too long", password = AccountSeeder.Password },
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/api/auth/sign-in")]
    [InlineData("/api/setup")]
    [InlineData("/api/account/password")]
    public void AccountEndpoint_WhenMapped_CarriesTheConfiguredBodyLimit(string route)
    {
        // The test server does not enforce body limits; Kestrel enforces the limit this metadata declares.
        using var factory = new TidholdServerFactory(Settings(("Tidhold:Accounts:RequestBodyLimit", "2048")));
        factory.CreateClient().Dispose();

        var endpoint = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Single(candidate => string.Equals("/" + candidate.RoutePattern.RawText?.TrimStart('/'), route, StringComparison.Ordinal));

        (endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize).Should().Be(2048);
    }

    [Fact]
    public async Task StaticFile_WhenVisitorIsNotSignedIn_IsServed()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/favicon.svg", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "the sign-in screen needs its files before anyone is signed in");
    }

    private static async Task<HttpStatusCode> SignInWithoutStateAsync(ApiSession session, string userName, string password)
    {
        using var response = await session.PostAsync("/api/auth/sign-in", new { userName, password, rememberMe = false }, Token);
        return response.StatusCode;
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
