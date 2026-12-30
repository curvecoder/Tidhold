using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;

namespace Tidhold.Server.Tests;

/// <summary>The lockdown that <c>tidholdctl lockdown</c> starts for a suspected compromise, and how it is lifted (ADR 0040).</summary>
public sealed class LockdownTests
{
    private const string Lockdown = "/api/admin/lockdown";
    private const string ClosedDetail = "The server is temporarily closed. Contact your administrator.";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StartRequest_WhenTheFileAsksToStart_SignsEveryoneOutAndRemovesTheFile()
    {
        using var factory = CreateFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var request = await StartLockdownAsync(factory);

        File.Exists(request).Should().BeFalse();
        (await administrator.GetStateAsync(Token)).GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
        (await ana.Api.GetStateAsync(Token)).GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task StartRequest_WhenApplied_RevokesAppPasswordsAndPendingAccountLinks()
    {
        using var factory = CreateFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, invitation) = await administrator.InviteAsync("bea", Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, appPassword) = await DavTestClients.CreateAppPasswordAsync(ana, "Laptop");

        await StartLockdownAsync(factory);
        using var dav = DavTestClients.Client(factory, "ana", appPassword);
        using var propfind = new HttpRequestMessage(new HttpMethod("PROPFIND"), new Uri("/dav/", UriKind.Relative));
        using var davResponse = await dav.SendAsync(propfind, Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var invitationResponse = await visitor.PostAsync("/api/auth/link", new { token = invitation }, Token);

        davResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        invitationResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task StartRequest_WhenApplied_RevokesTheApiTokensOfEveryAccount()
    {
        using var factory = CreateFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        await administrator.CreateTokenAsync(["status:read"]);

        await StartLockdownAsync(factory);
        using var client = factory.BearerClient(secret);
        using var response = await client.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await using var scope = factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ApiTokens.CountAsync(Token)).Should().Be(0);
    }

    [Fact]
    public async Task SignIn_WhenLockedDownAndNotAnAdministrator_Answers403SayingTheServerIsClosed()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("ana");
        await StartLockdownAsync(factory);
        using var session = await ApiSession.StartAsync(factory, Token);

        using var right = await session.SignInAsync("ana", AccountSeeder.Password, Token);
        using var wrong = await session.SignInAsync("ana", "not the password", Token);
        var state = await session.GetStateAsync(Token);

        right.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await right.ReadJsonAsync(Token)).GetProperty("detail").GetString().Should().Be(ClosedDetail);
        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "a wrong password tells nothing about the account");
        state.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task SignIn_WhenLockedDownAndNotAnAdministrator_AnswersInTheLanguageAsked()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("ana");
        await StartLockdownAsync(factory);
        using var session = await ApiSession.StartAsync(factory, Token);
        session.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");

        using var response = await session.SignInAsync("ana", AccountSeeder.Password, Token);

        (await response.ReadJsonAsync(Token)).GetProperty("detail").GetString().Should().NotBe(ClosedDetail).And.Contain("administrateur");
    }

    [Fact]
    public async Task SignIn_WhenLockedDownAndAnAdministrator_SignsIn()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("root", isAdministrator: true);
        await StartLockdownAsync(factory);
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.SignInAsync("root", AccountSeeder.Password, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Open_WhenLockedDown_AnswersAsForAnUnknownLinkAndTheOwnerSeesItSuspended()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("ana", isAdministrator: true);
        using var owner = await SignInAgainAsync(factory, "ana");
        await owner.UploadFileAsync("report.pdf", [1, 2, 3]);
        var token = await owner.LinkAsync("report.pdf");
        using var visitor = PublicLinkTestClient.Visitor(factory);

        await StartLockdownAsync(factory);
        using var page = await visitor.OpenAsync(token);
        using var download = await visitor.DownloadAsync(token);
        using var again = await SignInAgainAsync(factory, "ana");
        var links = await again.LinksAsync();

        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
        download.StatusCode.Should().Be(HttpStatusCode.NotFound);
        links[0].GetProperty("suspended").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Show_WhenLockedDown_SaysSinceWhenAndByWhom()
    {
        using var factory = CreateFactory();
        await StartLockdownAsync(factory);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.Client.GetAsync(new Uri(Lockdown, UriKind.Relative), Token);
        var view = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        view.GetProperty("active").GetBoolean().Should().BeTrue();
        view.GetProperty("startedBy").GetString().Should().Be(ActivityRecorder.ControlToolName);
    }

    [Fact]
    public async Task Lift_WhenNotReauthenticated_Answers403AskingForThePassword()
    {
        using var factory = CreateFactory();
        await StartLockdownAsync(factory);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.DeleteAsync(Lockdown, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadJsonAsync(Token)).GetProperty("type").GetString().Should().Be("reauthentication-required");
        (await ShowAsync(administrator)).GetProperty("active").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Lift_WhenReauthenticated_EndsTheLockdownLogsItAndTellsTheOtherAdministrators()
    {
        using var factory = CreateFactory();
        var other = await factory.CreateUserAsync("bea", isAdministrator: true);
        await factory.CreateUserAsync("ana");
        await StartLockdownAsync(factory);
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.DeleteAsync(Lockdown, Token);
        var view = await ShowAsync(administrator);
        using var session = await ApiSession.StartAsync(factory, Token);
        using var signIn = await session.SignInAsync("ana", AccountSeeder.Password, Token);
        var told = await ActivityOfAsync(factory, other, ActivityKind.LockdownLifted);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        view.GetProperty("active").GetBoolean().Should().BeFalse();
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        told.Should().ContainSingle().Which.Should().Be(AdministratorSession.UserName);
        log.Should().ContainSingle(line => line.Contains("event=lockdown-lifted", StringComparison.Ordinal))
            .Which.Should().Contain($"by=\"{AdministratorSession.UserName}\"");
    }

    [Fact]
    public async Task StartRequest_WhenApplied_LogsItAndTellsEveryAdministrator()
    {
        using var factory = CreateFactory();
        var administrator = await factory.CreateUserAsync("root", isAdministrator: true);

        await StartLockdownAsync(factory);
        var told = await ActivityOfAsync(factory, administrator, ActivityKind.LockdownStarted);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        told.Should().ContainSingle().Which.Should().Be(ActivityRecorder.ControlToolName);
        log.Should().ContainSingle(line => line.Contains("event=lockdown-started", StringComparison.Ordinal))
            .Which.Should().Contain($"by=\"{ActivityRecorder.ControlToolName}\"");
    }

    [Fact]
    public async Task LiftRequest_WhenTheFileAsksToLift_EndsTheLockdown()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("ana");
        await StartLockdownAsync(factory);

        await ApplyAsync(factory, "lift\n");
        using var session = await ApiSession.StartAsync(factory, Token);
        using var response = await session.SignInAsync("ana", AccountSeeder.Password, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task StartRequest_WhenTheFileAsksSomethingElse_RefusesItAndChangesNothing()
    {
        using var factory = CreateFactory();
        await factory.CreateUserAsync("ana");

        var request = await ApplyAsync(factory, "begin\n");
        using var session = await ApiSession.StartAsync(factory, Token);
        using var response = await session.SignInAsync("ana", AccountSeeder.Password, Token);

        File.Exists(request).Should().BeFalse();
        File.Exists(request + ".refused").Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task StartRequest_WhenSessionsAreCheckedEveryFiveMinutes_RefusesACookieIssuedBeforeOnItsFirstRequest()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:05:00" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        await StartLockdownAsync(factory);
        var state = await ana.Api.GetStateAsync(Token);

        state.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("second-factors/reset")]
    [InlineData("")]
    public async Task Account_WhenDisabledResetOrDeleted_RefusesItsSessionsOnTheirFirstRequest(string action)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:05:00" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var done = action.Length == 0
            ? await administrator.DeleteAsync($"/api/admin/users/{ana.UserId}", Token)
            : await administrator.PostAsync($"/api/admin/users/{ana.UserId}/{action}", body: null, Token);
        var state = await ana.Api.GetStateAsync(Token);

        done.StatusCode.Should().Be(HttpStatusCode.NoContent);
        state.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task StartRequest_WhenTheFileWasNotWrittenByRoot_RefusesItAndChangesNothing()
    {
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" },
            UntrustedRequestFiles.Use);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var request = await StartLockdownAsync(factory);
        var state = await ana.Api.GetStateAsync(Token);

        File.Exists(request).Should().BeFalse();
        File.Exists(request + ".refused").Should().BeTrue();
        state.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Object);
        (await IsLockedDownAsync(factory)).Should().BeFalse();
    }

    [Theory]
    [InlineData("Tidhold:Emergency:LockdownRequestFile", "../lockdown")]
    [InlineData("Tidhold:Emergency:LockdownRequestFile", "requests/lockdown")]
    [InlineData("Tidhold:Emergency:AdministratorRecoveryRequestFile", "/var/tmp/recover-administrator")]
    [InlineData("Tidhold:Emergency:AdministratorRecoveryRequestFile", "..")]
    [InlineData("Tidhold:Emergency:MaximumRecoveryLinkLifetime", "00:00:00")]
    public void Start_WhenAnEmergencySettingIsInvalid_FailsWithMessageNamingTheSetting(string key, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain(key);
    }

    [Fact]
    public async Task StartRequest_WhenTheFileCannotBeRead_GoesOnAndLeavesIt()
    {
        using var factory = CreateFactory();
        var request = Path.Combine(factory.DataDirectory, "lockdown");
        await File.WriteAllTextAsync(request, "start\n", Token);

        using (new FileStream(request, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await factory.Services.GetRequiredService<LockdownRequest>().ApplyAsync(Token);
        }

        File.Exists(request).Should().BeTrue();
    }

    private static TidholdServerFactory CreateFactory() =>
        new(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" });

    private static Task<string> StartLockdownAsync(TidholdServerFactory factory) => ApplyAsync(factory, "start\n");

    private static async Task<string> ApplyAsync(TidholdServerFactory factory, string content)
    {
        var request = Path.Combine(factory.DataDirectory, "lockdown");
        await File.WriteAllTextAsync(request, content, Token);
        await factory.Services.GetRequiredService<LockdownRequest>().ApplyAsync(Token);
        return request;
    }

    private static async Task<bool> IsLockedDownAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Lockdowns.AnyAsync(Token);
    }

    private static async Task<ShareTestSession> SignInAgainAsync(TidholdServerFactory factory, string userName)
    {
        var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(userName, AccountSeeder.Password, Token)).Dispose();
        return new ShareTestSession(session, (await factory.FindUserAsync(userName)).Id);
    }

    private static async Task<JsonElement> ShowAsync(ApiSession administrator)
    {
        using var response = await administrator.Client.GetAsync(new Uri(Lockdown, UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.ReadJsonAsync(Token);
    }

    private static async Task<List<string?>> ActivityOfAsync(TidholdServerFactory factory, Guid recipient, ActivityKind kind)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ActivityEntries.AsNoTracking()
            .Where(entry => entry.RecipientId == recipient && entry.Kind == kind)
            .Select(entry => entry.Actor)
            .ToListAsync(Token);
    }

    // As an administrator whose role is taken back while the lockdown runs.
    [Fact]
    public async Task Access_WhenLockedDownAndNoLongerAnAdministrator_ClosesTheAppPasswordAndTheSession()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, appPassword) = await DavTestClients.CreateAppPasswordAsync(ana, "Laptop");
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            database.Lockdowns.Add(new ServerLockdown { StartedAt = DateTimeOffset.UtcNow, StartedBy = "test" });
            await database.SaveChangesAsync(Token);
        }

        using var dav = DavTestClients.Client(factory, "ana", appPassword);
        using var propfind = new HttpRequestMessage(new HttpMethod("PROPFIND"), new Uri("/dav/", UriKind.Relative));
        using var response = await dav.SendAsync(propfind, Token);
        var state = await ana.Api.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        state.GetProperty("user").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task MayPredate_AfterARestart_ChecksTheSessionsOfADeletedAccount()
    {
        using var factory = CreateFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.ReauthenticateAsync(Token);
        var issued = DateTimeOffset.UtcNow.AddMinutes(-1);
        (await administrator.DeleteAsync($"/api/admin/users/{ana.UserId}", Token)).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();

        var mayPredate = await new Accounts.SessionRevocations().MayPredateAsync(scope.ServiceProvider.GetRequiredService<TidholdDbContext>(), ana.UserId, issued, Token);

        mayPredate.Should().BeTrue();
    }
}
