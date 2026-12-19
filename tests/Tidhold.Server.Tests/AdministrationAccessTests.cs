using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class AdministrationAccessTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Users_WhenAdministratorSignedInWithTwoFactors_ListsTheAccounts()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await factory.CreateUserAsync("alice");

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        var users = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        users.EnumerateArray().Select(user => user.GetProperty("userName").GetString()).Should().BeEquivalentTo("alice", AdministratorSession.UserName);
    }

    [Fact]
    public async Task Users_WhenAdministratorSignedInWithThePasswordOnly_Answers403()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("root", isAdministrator: true);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("root", AccountSeeder.Password, Token)).Dispose();

        using var response = await session.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("second factor");
    }

    [Fact]
    public async Task Users_WhenCallerIsNotAdministrator_Answers403EvenWithTwoFactors()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();
        await session.EnableAuthenticatorAsync(Token);

        using var response = await session.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Users_WhenNotSignedIn_Answers401()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Users_WhenClientIsOutsideTheAllowedNetworks_Answers403()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Administration:AllowedNetworks:0"] = "10.0.0.0/8",
        });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("network");
    }

    [Fact]
    public void Start_WhenAnAllowedNetworkIsNotANetwork_StopsWithTheSettingName()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Administration:AllowedNetworks:0"] = "not a network",
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Which.ToString().Should().Contain("Tidhold:Administration:AllowedNetworks");
    }
}
