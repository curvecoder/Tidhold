using System.Net;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>Service accounts, through which a program such as Home Assistant writes in the chat (ADR 0041).</summary>
public sealed class ServiceAccountTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_ByAnAdministrator_ListsAServiceAccountWithoutPassword()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync("/api/admin/service-accounts", new { displayName = "Home Assistant" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var summary = await response.ReadJsonAsync(Token);
        summary.GetProperty("displayName").GetString().Should().Be("Home Assistant");
        summary.GetProperty("isServiceAccount").GetBoolean().Should().BeTrue();
        summary.GetProperty("isAdministrator").GetBoolean().Should().BeFalse();
        summary.GetProperty("apiTokenCount").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task SignIn_AsAServiceAccount_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, userName) = await administrator.CreateServiceAccountAsync("Home Assistant");
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var response = await visitor.SignInAsync(userName, string.Empty, Token);

        response.IsSuccessStatusCode.Should().BeFalse();
    }

    [Fact]
    public async Task Send_WithAServiceTokenInAConversationAPersonStarted_PostsTheMessage()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (service, _) = await administrator.CreateServiceAccountAsync("Home Assistant");
        var secret = await administrator.CreateServiceTokenAsync(service, ["chat:write", "chat:read"]);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var conversation = await ana.CreateConversationAsync([service]);
        using var client = factory.BearerClient(secret);

        using var response = await client.PostAsync(
            new Uri($"/api/v1/chat/conversations/{conversation}/messages", UriKind.Relative), JsonBody(new { text = "The front door is open." }), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        ChatRequests.Texts(await ana.MessagesAsync(conversation)).Should().Contain("The front door is open.");
    }

    [Fact]
    public async Task Send_WithAServiceTokenInAConversationItIsNotIn_IsNotFound()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (service, _) = await administrator.CreateServiceAccountAsync("Home Assistant");
        var secret = await administrator.CreateServiceTokenAsync(service, ["chat:write"]);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var conversation = await ana.CreateConversationAsync([bob]);
        using var client = factory.BearerClient(secret);

        using var response = await client.PostAsync(new Uri($"/api/v1/chat/conversations/{conversation}/messages", UriKind.Relative), JsonBody(new { text = "Hi" }), Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateConversation_WithAServiceToken_IsForbidden()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (service, _) = await administrator.CreateServiceAccountAsync("Home Assistant");
        var secret = await administrator.CreateServiceTokenAsync(service, ["chat:write"]);
        var ana = await factory.CreateUserAsync("ana");
        using var client = factory.BearerClient(secret);

        using var response = await client.PostAsync(new Uri("/api/v1/chat/conversations", UriKind.Relative), JsonBody(new { userIds = new[] { ana } }), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("files:read")]
    [InlineData("status:read")]
    public async Task CreateServiceToken_WithARightOutsideTheChat_IsRefused(string scope)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (service, _) = await administrator.CreateServiceAccountAsync("Home Assistant");

        using var response = await administrator.RequestServiceTokenAsync(service, [scope]);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateServiceToken_ForThePersonOfAnAccount_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var ana = await factory.CreateUserAsync("ana");

        using var response = await administrator.RequestServiceTokenAsync(ana, ["chat:write"]);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task People_OfAPerson_MarksTheServiceAccountEvenWhenTheDirectoryIsSharedGroups()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:Directory"] = "SharedGroups" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (service, _) = await administrator.CreateServiceAccountAsync("Home Assistant");
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var people = (await ana.GetJsonAsync("/api/chat/people")).GetProperty("people").EnumerateArray().ToList();

        people.Should().ContainSingle(person => person.GetProperty("id").GetGuid() == service)
            .Which.GetProperty("isService").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Directory_OfFileSharing_LeavesServiceAccountsOut()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await administrator.CreateServiceAccountAsync("Home Assistant");
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var found = await ana.GetJsonAsync("/api/directory?query=Home");

        found.GetProperty("users").GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData("administrator/grant")]
    [InlineData("reset-link")]
    public async Task Change_OfAServiceAccountThatOnlyAPersonCanHave_IsRefused(string change)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (service, _) = await administrator.CreateServiceAccountAsync("Home Assistant");
        await administrator.ReauthenticateAsync(Token);

        using var response = await administrator.PostAsync($"/api/admin/users/{service}/{change}", null, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AddMember_OfAServiceAccountToAGroup_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (service, _) = await administrator.CreateServiceAccountAsync("Home Assistant");
        using var created = await administrator.PostAsync("/api/admin/groups", new { name = "Family" }, Token);
        var group = (await created.ReadJsonAsync(Token)).GetProperty("id").GetGuid();

        using var response = await administrator.SendContentAsync(HttpMethod.Put, $"/api/admin/groups/{group}/members/{service}", new StringContent(string.Empty), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RevokeAll_ByAnAdministrator_EndsEveryTokenOfTheAccount()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (_, secret) = await ana.Api.CreateTokenAsync(["files:read"]);
        (await UserSummaryAsync(administrator, ana.UserId)).GetProperty("apiTokenCount").GetInt32().Should().Be(1);

        using var response = await administrator.DeleteAsync($"/api/admin/users/{ana.UserId}/api-tokens", Token);
        using var client = factory.BearerClient(secret);
        using var after = await client.GetPathAsync("/api/v1/files/list?path=");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.ReadJsonAsync(Token)).GetProperty("revoked").GetInt32().Should().Be(1);
        after.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await UserSummaryAsync(administrator, ana.UserId)).GetProperty("apiTokenCount").GetInt32().Should().Be(0);
    }

    private static StringContent JsonBody(object body) => new(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");

    private static async Task<JsonElement> UserSummaryAsync(ApiSession administrator, Guid id)
    {
        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/users", UriKind.Relative), Token);
        return (await response.ReadJsonAsync(Token)).EnumerateArray().Single(user => user.GetProperty("id").GetGuid() == id);
    }
}
