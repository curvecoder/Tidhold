using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class UserAdministrationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> ImmediateSessionChecks() =>
        new(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" };

    [Fact]
    public async Task Create_WhenUserNameIsTaken_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await factory.CreateUserAsync("bob");

        using var response = await administrator.PostAsync("/api/admin/users", new { userName = "bob", displayName = "Bob", isAdministrator = false }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WhenAskedForAnAdministrator_GivesTheRole()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        await administrator.ReauthenticateAsync(Token);
        using var response = await administrator.PostAsync("/api/admin/users", new { userName = "carol", displayName = "Carol", isAdministrator = true }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await IsAdministratorAsync(factory, "carol")).Should().BeTrue();
    }

    [Fact]
    public async Task Disable_WhenApplied_RefusesSignInAndEndsTheSessions()
    {
        using var factory = new TidholdServerFactory(ImmediateSessionChecks());
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        using var bob = await ApiSession.StartAsync(factory, Token);
        (await bob.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();

        using var disabled = await administrator.PostAsync($"/api/admin/users/{bobId}/disable", body: null, Token);
        var bobState = await bob.GetStateAsync(Token);
        using var signIn = await bob.SignInAsync("bob", AccountSeeder.Password, Token);

        disabled.StatusCode.Should().Be(HttpStatusCode.NoContent);
        bobState.GetProperty("user").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        signIn.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Disable_WhenAppliedBetweenThePasswordAndTheCode_RefusesTheCode()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        string sharedKey;
        using (var setup = await ApiSession.StartAsync(factory, Token))
        {
            (await setup.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
            (sharedKey, _) = await setup.EnableAuthenticatorAsync(Token);
        }

        using var bob = await ApiSession.StartAsync(factory, Token);
        (await bob.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
        (await administrator.PostAsync($"/api/admin/users/{bobId}/disable", body: null, Token)).Dispose();
        using var code = await bob.PostAsync(
            "/api/auth/sign-in/second-factor",
            new { code = TotpCalculator.CodeFor(sharedKey, DateTimeOffset.UtcNow), rememberMe = false },
            Token);

        code.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Disable_WhenApplied_RefusesThePasskeysOfTheAccount()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        using var authenticator = new SoftwareAuthenticator();
        using (var setup = await ApiSession.StartAsync(factory, Token))
        {
            (await setup.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
            using var optionsResponse = await setup.PostAsync("/api/account/passkeys/options", body: null, Token);
            var options = await optionsResponse.ReadJsonAsync(Token);
            using var registered = await setup.PostAsync(
                "/api/account/passkeys",
                new { credential = authenticator.CreateCredential(options), name = "Phone", currentPassword = AccountSeeder.Password },
                Token);
            registered.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        (await administrator.PostAsync($"/api/admin/users/{bobId}/disable", body: null, Token)).Dispose();
        using var bob = await ApiSession.StartAsync(factory, Token);
        using var requestOptions = await bob.PostAsync("/api/auth/passkey/options", body: null, Token);
        var assertion = authenticator.GetAssertion(await requestOptions.ReadJsonAsync(Token));
        using var signIn = await bob.PostAsync("/api/auth/passkey/sign-in", new { credential = assertion, rememberMe = false }, Token);

        signIn.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Enable_WhenApplied_LetsTheUserSignInAgain()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        (await administrator.PostAsync($"/api/admin/users/{bobId}/disable", body: null, Token)).Dispose();

        using var enabled = await administrator.PostAsync($"/api/admin/users/{bobId}/enable", body: null, Token);
        using var bob = await ApiSession.StartAsync(factory, Token);
        using var signIn = await bob.SignInAsync("bob", AccountSeeder.Password, Token);

        enabled.StatusCode.Should().Be(HttpStatusCode.NoContent);
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("administrator/revoke")]
    [InlineData("second-factors/reset")]
    public async Task Change_WhenTargetIsTheAdministratorThemself_Answers409(string action)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var self = await factory.FindUserAsync(AdministratorSession.UserName);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.PostAsync($"/api/admin/users/{self.Id}/{action}", body: null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Disable_WhenTheUserRefreshesTheirSessionBeforeItIsChecked_StillEndsIt()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:01:00" },
            services => services.AddSingleton<TimeProvider>(clock));
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        using var bob = await ApiSession.StartAsync(factory, Token);
        (await bob.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();

        (await administrator.PostAsync($"/api/admin/users/{bobId}/disable", body: null, Token)).Dispose();
        (await bob.PostAsync("/api/account/authenticator/key", body: null, Token)).Dispose();
        clock.Advance(TimeSpan.FromMinutes(2));
        var state = await bob.GetStateAsync(Token);

        state.GetProperty("user").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task ResetLink_WhenTargetIsTheAdministratorThemself_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var self = await factory.FindUserAsync(AdministratorSession.UserName);

        await administrator.ReauthenticateAsync(Token);
        using var response = await administrator.PostAsync($"/api/admin/users/{self.Id}/reset-link", body: null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Disable_WhenApplied_TheLinksOfTheAccountStopWorking()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (bobId, token) = await administrator.InviteAsync("bob", Token);

        (await administrator.PostAsync($"/api/admin/users/{bobId}/disable", body: null, Token)).Dispose();
        (await administrator.PostAsync($"/api/admin/users/{bobId}/enable", body: null, Token)).Dispose();
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var response = await visitor.SetPasswordWithLinkAsync(token, "a brand new passphrase", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Change_WhenUserDoesNotExist_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync($"/api/admin/users/{Guid.NewGuid()}/disable", body: null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Administrator_WhenGrantedThenRevoked_ChangesTheRole()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");

        await administrator.ReauthenticateAsync(Token);
        using var granted = await administrator.PostAsync($"/api/admin/users/{bobId}/administrator/grant", body: null, Token);
        var afterGrant = await IsAdministratorAsync(factory, "bob");
        using var revoked = await administrator.PostAsync($"/api/admin/users/{bobId}/administrator/revoke", body: null, Token);

        granted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterGrant.Should().BeTrue();
        revoked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await IsAdministratorAsync(factory, "bob")).Should().BeFalse();
    }

    [Fact]
    public async Task SecondFactors_WhenResetByAnAdministrator_RemovesTheAuthenticatorAndThePasskeys()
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
        using var reset = await administrator.PostAsync($"/api/admin/users/{bobId}/second-factors/reset", body: null, Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var signIn = await visitor.SignInAsync("bob", AccountSeeder.Password, Token);

        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await signIn.ReadJsonAsync(Token)).GetProperty("result").GetString().Should().Be("signed-in");
    }

    [Fact]
    public async Task Users_WhenListed_ShowTheStateOfEachAccount()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (bobId, _) = await administrator.InviteAsync("bob", Token);
        (await administrator.PostAsync($"/api/admin/users/{bobId}/disable", body: null, Token)).Dispose();

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        var bob = (await response.ReadJsonAsync(Token)).EnumerateArray().Single(user => string.Equals(user.GetProperty("userName").GetString(), "bob", StringComparison.Ordinal));

        bob.GetProperty("id").GetGuid().Should().Be(bobId);
        bob.GetProperty("isDisabled").GetBoolean().Should().BeTrue();
        bob.GetProperty("invitationPending").GetBoolean().Should().BeTrue();
        bob.GetProperty("isAdministrator").GetBoolean().Should().BeFalse();
        bob.GetProperty("twoFactorEnabled").GetBoolean().Should().BeFalse();
        bob.GetProperty("passkeyCount").GetInt32().Should().Be(0);
    }

    [Theory]
    [InlineData("reset-link")]
    [InlineData("administrator/grant")]
    [InlineData("second-factors/reset")]
    public async Task Post_WhenItGivesAWayIn_AsksForThePasswordAgain(string action)
    {
        using var factory = new TidholdServerFactory();
        var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (bobId, _) = await administrator.InviteAsync("bob", Token);

        using var refused = await administrator.PostAsync($"/api/admin/users/{bobId}/{action}", body: null, Token);
        using var created = await administrator.PostAsync("/api/admin/users", new { userName = "carol", displayName = "Carol", isAdministrator = true }, Token);
        var type = (await refused.ReadJsonAsync(Token)).GetProperty("type").GetString();
        await administrator.ReauthenticateAsync(Token);
        using var accepted = await administrator.PostAsync($"/api/admin/users/{bobId}/{action}", body: null, Token);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        type.Should().Be("reauthentication-required");
        created.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        accepted.IsSuccessStatusCode.Should().BeTrue();
    }

    private static async Task<bool> IsAdministratorAsync(TidholdServerFactory factory, string userName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        var user = await users.FindByNameAsync(userName) ?? throw new InvalidOperationException($"No user {userName}.");
        return await users.IsInRoleAsync(user, AccountRoles.Administrator);
    }
}
