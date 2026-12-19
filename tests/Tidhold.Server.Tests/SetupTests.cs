using System.Net;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class SetupTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task State_WhenNoAccountExists_RequiresSetup()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        var state = await session.GetStateAsync(Token);

        state.GetProperty("setupRequired").GetBoolean().Should().BeTrue();
        state.GetProperty("user").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
    }

    [Fact]
    public async Task Start_WhenNoAccountExists_WritesTheSetupCodeToTheDataDirectory()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        var code = await File.ReadAllTextAsync(SetupCodePath(factory), Token);

        code.Trim().Should().MatchRegex("^[A-Z2-7]{4}(-[A-Z2-7]{4}){5}$");
    }

    [Fact]
    public async Task Setup_WhenCodeIsCorrect_CreatesASignedInAdministratorAndDeletesTheCode()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostAsync("/api/setup", SetupRequest(await ReadCodeAsync(factory)), Token);
        var state = await session.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        state.GetProperty("setupRequired").GetBoolean().Should().BeFalse();
        state.GetProperty("user").GetProperty("userName").GetString().Should().Be("owner");
        state.GetProperty("user").GetProperty("isAdministrator").GetBoolean().Should().BeTrue();
        File.Exists(SetupCodePath(factory)).Should().BeFalse();
    }

    [Fact]
    public async Task Setup_WhenCodeIsTypedInLowerCaseWithoutDashes_IsAccepted()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);
        var typed = (await ReadCodeAsync(factory)).Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant();

        using var response = await session.PostAsync("/api/setup", SetupRequest(typed), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Setup_WhenCodeIsWrong_IsRefusedAndLogged()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostAsync("/api/setup", SetupRequest("AAAA-AAAA-AAAA-AAAA-AAAA-AAAA"), Token);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        log.Should().ContainSingle(line => line.Contains("event=setup-code-rejected", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Setup_WhenAnAccountAlreadyExists_IsRefusedEvenWithTheOldCode()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);
        var code = await ReadCodeAsync(factory);
        (await session.PostAsync("/api/setup", SetupRequest(code), Token)).Dispose();
        using var other = await ApiSession.StartAsync(factory, Token);

        using var response = await other.PostAsync("/api/setup", SetupRequest(code, userName: "intruder"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Setup_WhenPasswordIsShorterThanTheMinimum_ReturnsTheReason()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.PostAsync("/api/setup", SetupRequest(await ReadCodeAsync(factory), password: "short"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("12");
    }

    [Fact]
    public async Task Start_WhenAnAccountExists_WritesNoSetupCode()
    {
        using var factory = new TidholdServerFactory();
        using (await ApiSession.StartAsync(factory, Token))
        {
            await factory.CreateUserAsync("owner", isAdministrator: true);
        }

        using var restarted = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Storage:DataDirectory"] = factory.DataDirectory });
        using var session = await ApiSession.StartAsync(restarted, Token);
        var state = await session.GetStateAsync(Token);

        File.Exists(SetupCodePath(factory)).Should().BeFalse();
        state.GetProperty("setupRequired").GetBoolean().Should().BeFalse();
    }

    private static string SetupCodePath(TidholdServerFactory factory) => Path.Combine(factory.DataDirectory, "setup-code");

    private static async Task<string> ReadCodeAsync(TidholdServerFactory factory) =>
        (await File.ReadAllTextAsync(SetupCodePath(factory), Token)).Trim();

    private static object SetupRequest(string code, string userName = "owner", string password = AccountSeeder.Password) =>
        new { setupCode = code, userName, displayName = "Owner", password };
}
