using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class GroupAdministrationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_WhenMembersAreAdded_ListsTheGroupWithThem()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var aliceId = await factory.CreateUserAsync("alice");
        await factory.CreateUserAsync("bob");

        var groupId = await CreateGroupAsync(administrator, "Family");
        using var added = await administrator.PutAsync($"/api/admin/groups/{groupId}/members/{aliceId}", Token);
        var group = (await ListAsync(administrator)).Single();

        added.StatusCode.Should().Be(HttpStatusCode.NoContent);
        group.GetProperty("name").GetString().Should().Be("Family");
        group.GetProperty("members").EnumerateArray().Select(member => member.GetProperty("userName").GetString()).Should().Equal("alice");
    }

    [Fact]
    public async Task Create_WhenTheNameExistsWithAnotherCase_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await CreateGroupAsync(administrator, "Family");

        using var response = await administrator.PostAsync("/api/admin/groups", new { name = "FAMILY" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a name that is far too long for the configured limit of this test")]
    [InlineData("Fam\u0007ily")]
    [InlineData("Fam\u200Bily")]
    public async Task Create_WhenTheNameIsEmptyOrTooLong_Answers400(string name)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Groups:NameMaximumLength"] = "20" });
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync("/api/admin/groups", new { name }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WhenTheNameDiffersOnlyByUnicodeForm_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await CreateGroupAsync(administrator, "Caf\u00E9");

        using var response = await administrator.PostAsync("/api/admin/groups", new { name = "Cafe\u0301" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Rename_WhenTheNameIsFree_ChangesIt()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var groupId = await CreateGroupAsync(administrator, "Family");

        using var renamed = await administrator.PostAsync($"/api/admin/groups/{groupId}/rename", new { name = "Relatives" }, Token);

        renamed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListAsync(administrator)).Single().GetProperty("name").GetString().Should().Be("Relatives");
    }

    [Fact]
    public async Task Rename_WhenAnotherGroupHasTheName_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await CreateGroupAsync(administrator, "Family");
        var groupId = await CreateGroupAsync(administrator, "Friends");

        using var renamed = await administrator.PostAsync($"/api/admin/groups/{groupId}/rename", new { name = "family" }, Token);

        renamed.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AddMember_WhenTheUserDoesNotExist_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var groupId = await CreateGroupAsync(administrator, "Family");

        using var response = await administrator.PutAsync($"/api/admin/groups/{groupId}/members/{Guid.NewGuid()}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveMember_WhenTheUserIsMember_RemovesOnlyThem()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var aliceId = await factory.CreateUserAsync("alice");
        var bobId = await factory.CreateUserAsync("bob");
        var groupId = await CreateGroupAsync(administrator, "Family");
        (await administrator.PutAsync($"/api/admin/groups/{groupId}/members/{aliceId}", Token)).Dispose();
        (await administrator.PutAsync($"/api/admin/groups/{groupId}/members/{bobId}", Token)).Dispose();

        using var removed = await administrator.DeleteAsync($"/api/admin/groups/{groupId}/members/{aliceId}", Token);
        var members = (await ListAsync(administrator)).Single().GetProperty("members").EnumerateArray().Select(member => member.GetProperty("userName").GetString());

        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        members.Should().Equal("bob");
    }

    [Fact]
    public async Task Delete_WhenTheGroupExists_RemovesItAndItsMemberships()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var aliceId = await factory.CreateUserAsync("alice");
        var groupId = await CreateGroupAsync(administrator, "Family");
        (await administrator.PutAsync($"/api/admin/groups/{groupId}/members/{aliceId}", Token)).Dispose();

        using var deleted = await administrator.DeleteAsync($"/api/admin/groups/{groupId}", Token);
        using var again = await administrator.DeleteAsync($"/api/admin/groups/{groupId}", Token);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ListAsync(administrator)).Should().BeEmpty();
    }

    [Fact]
    public async Task AccountGroups_WhenTheUserIsMember_ListsOnlyTheirGroups()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var aliceId = await factory.CreateUserAsync("alice");
        var familyId = await CreateGroupAsync(administrator, "Family");
        await CreateGroupAsync(administrator, "Work");
        (await administrator.PutAsync($"/api/admin/groups/{familyId}/members/{aliceId}", Token)).Dispose();
        using var alice = await ApiSession.StartAsync(factory, Token);
        (await alice.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();

        using var response = await alice.Client.GetAsync(new Uri("/api/account/groups", UriKind.Relative), Token);
        var groups = await response.ReadJsonAsync(Token);

        groups.EnumerateArray().Select(group => group.GetProperty("name").GetString()).Should().Equal("Family");
    }

    [Fact]
    public async Task Groups_WhenCallerIsNotAdministrator_Answers403()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var alice = await ApiSession.StartAsync(factory, Token);
        (await alice.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();

        using var response = await alice.PostAsync("/api/admin/groups", new { name = "Family" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static async Task<Guid> CreateGroupAsync(ApiSession administrator, string name)
    {
        using var response = await administrator.PostAsync("/api/admin/groups", new { name }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(ApiSession administrator)
    {
        using var response = await administrator.Client.GetAsync(new Uri("/api/admin/groups", UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return [.. (await response.ReadJsonAsync(Token)).EnumerateArray()];
    }
}
