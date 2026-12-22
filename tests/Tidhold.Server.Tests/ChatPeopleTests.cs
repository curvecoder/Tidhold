using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Tidhold.Server.Tests;

/// <summary>The people one can write to, and whether they are there (ADR 0038).</summary>
public sealed class ChatPeopleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> SharedGroups => new(StringComparer.Ordinal) { ["Tidhold:Chat:Directory"] = "SharedGroups" };

    [Fact]
    public async Task People_WhenTheDirectoryIsEveryone_ListsTheActiveAccountsWithoutTheCallerOrTheirAddresses()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await factory.CreateUserAsync("bob");
        await factory.CreateUserAsync("cleo");
        await factory.DisableAsync(await factory.CreateUserAsync("gone"));

        var directory = await ana.GetJsonAsync("/api/chat/people");
        var people = directory.GetProperty("people");

        ChatRequests.Names(people).Should().Equal("bob", "cleo");
        people.EnumerateArray().SelectMany(person => person.EnumerateObject().Select(property => property.Name)).Distinct(StringComparer.Ordinal)
            .Should().BeEquivalentTo("id", "displayName", "presence", "isService");
    }

    [Fact]
    public async Task People_WhenTheDirectoryIsSharedGroups_ListsOnlyThePeopleSharingAGroupAndTheCallersGroups()
    {
        using var factory = new TidholdServerFactory(SharedGroups);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var cleo = await factory.CreateUserAsync("cleo");
        await factory.CreateGroupAsync("Family", ana.UserId, bob);
        await factory.CreateGroupAsync("Work", cleo);

        var directory = await ana.GetJsonAsync("/api/chat/people");

        ChatRequests.Names(directory.GetProperty("people")).Should().Equal("bob");
        directory.GetProperty("groups").EnumerateArray().Select(group => group.GetProperty("name").GetString()).Should().Equal("Family");
    }

    [Fact]
    public async Task CreateConversation_WithSomeoneOutsideTheDirectory_Answers400()
    {
        using var factory = new TidholdServerFactory(SharedGroups);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var cleo = await factory.CreateUserAsync("cleo");

        using var response = await ana.Api.PostAsync("/api/chat/conversations", new { userIds = new[] { cleo }, groupIds = Array.Empty<Guid>() }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task People_AfterAHeartbeat_ShowThePersonOnlineThenAwayThenOffline()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Tidhold:Chat:PresenceOnlineWindow"] = "00:02:00",
                ["Tidhold:Chat:PresenceAwayWindow"] = "00:15:00",
            },
            services => services.AddSingleton<TimeProvider>(clock));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        var before = await PresenceOfAsync(ana, "bob");
        using var beat = await bob.Api.PostAsync("/api/chat/heartbeat", null, Token);
        var online = await PresenceOfAsync(ana, "bob");
        clock.Advance(TimeSpan.FromMinutes(3));
        var away = await PresenceOfAsync(ana, "bob");
        clock.Advance(TimeSpan.FromMinutes(13));
        var offline = await PresenceOfAsync(ana, "bob");

        beat.StatusCode.Should().Be(HttpStatusCode.OK);
        (await beat.ReadJsonAsync(Token)).GetProperty("intervalSeconds").GetInt32().Should().Be(60);
        before.Should().Be("offline");
        online.Should().Be("online");
        away.Should().Be("away");
        offline.Should().Be("offline");
    }

    [Fact]
    public async Task People_WhenThePersonHidesTheirPresence_ShowNoState()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        (await bob.Api.PostAsync("/api/chat/heartbeat", null, Token)).Dispose();

        using var hidden = await bob.PutJsonAsync("/api/chat/presence", new { hidden = true });
        var preference = await bob.GetJsonAsync("/api/chat/presence");
        var seen = await PresenceOfAsync(ana, "bob");

        hidden.StatusCode.Should().Be(HttpStatusCode.NoContent);
        preference.GetProperty("hidden").GetBoolean().Should().BeTrue();
        seen.Should().BeNull();
    }

    [Fact]
    public async Task List_WhenAMemberIsOutsideTheCallersDirectory_ShowsNoPresenceForThem()
    {
        using var factory = new TidholdServerFactory(SharedGroups);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var cleo = await ShareTestSession.SignInAsync(factory, "cleo");
        await factory.CreateGroupAsync("Family", ana.UserId, bob.UserId);
        await factory.CreateGroupAsync("Work", bob.UserId, cleo.UserId);
        (await cleo.Api.PostAsync("/api/chat/heartbeat", null, Token)).Dispose();
        await bob.CreateConversationAsync(users: [ana.UserId, cleo.UserId], title: "Weekend");

        var members = (await ana.ConversationsAsync())[0].GetProperty("members").EnumerateArray()
            .ToDictionary(member => member.GetProperty("displayName").GetString() ?? string.Empty, member => member.GetProperty("presence"), StringComparer.Ordinal);

        members["bob"].GetString().Should().Be("offline");
        members["cleo"].ValueKind.Should().Be(JsonValueKind.Null, "cleo shares no group with ana");
    }

    [Theory]
    [InlineData("Tidhold:Chat:PresenceAwayWindow", "00:01:00")]
    [InlineData("Tidhold:Chat:PresenceHeartbeatInterval", "00:05:00")]
    [InlineData("Tidhold:Chat:Directory", "Nobody")]
    [InlineData("Tidhold:Chat:MaximumListedPeople", "0")]
    public void Start_WhenAPresenceOrDirectorySettingIsInconsistent_FailsNamingTheSetting(string key, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value });

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Which.ToString().Should().Contain(key);
    }

    private static async Task<string?> PresenceOfAsync(ShareTestSession session, string name)
    {
        var people = (await session.GetJsonAsync("/api/chat/people")).GetProperty("people");
        var person = people.EnumerateArray().Single(entry => string.Equals(entry.GetProperty("displayName").GetString(), name, StringComparison.Ordinal));
        return person.GetProperty("presence").GetString();
    }
}
