using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>Leaving, coming back, removing and inviting in a group conversation (ADR 0038).</summary>
public sealed class ChatGroupTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_WhenTheConversationIsAGroup_SaysSoAndWhetherTheCallerStartedIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var cleo = await factory.CreateUserAsync("cleo");
        var group = await ana.CreateConversationAsync(users: [bob.UserId, cleo], title: "Trip");
        var direct = await ana.CreateConversationAsync(users: [bob.UserId]);

        var anaList = (await ana.ConversationsAsync()).ToDictionary(entry => entry.GetProperty("id").GetGuid());
        var bobList = (await bob.ConversationsAsync()).ToDictionary(entry => entry.GetProperty("id").GetGuid());

        anaList[group].GetProperty("isGroup").GetBoolean().Should().BeTrue();
        anaList[group].GetProperty("isCreator").GetBoolean().Should().BeTrue();
        bobList[group].GetProperty("isCreator").GetBoolean().Should().BeFalse();
        anaList[direct].GetProperty("isGroup").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Leave_WhenAGroupMemberLeaves_EndsTheirAccessAndShowsANoticeToTheOthers()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;

        using var left = await bob.PostToConversationAsync(conversation, "leave");
        await ana.SendMessageAsync(conversation, "after bob left");
        using var read = await bob.Api.Client.GetAsync(new Uri($"/api/chat/conversations/{conversation}/messages", UriKind.Relative), Token);
        var leftList = await bob.GetJsonAsync("/api/chat/conversations/left");

        left.StatusCode.Should().Be(HttpStatusCode.NoContent);
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.ConversationsAsync()).Should().BeEmpty();
        leftList.EnumerateArray().Select(entry => entry.GetProperty("id").GetGuid()).Should().Equal(conversation);
        ChatRequests.Notices(await ana.MessagesAsync(conversation)).Should().Equal(("left", "bob", null));
        ChatRequests.Names((await ana.ConversationsAsync())[0].GetProperty("members")).Should().Equal("cleo");
    }

    [Fact]
    public async Task Leave_WhenTheConversationIsBetweenTwoPeople_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await ana.CreateConversationAsync(users: [bob.UserId]);

        using var left = await bob.PostToConversationAsync(conversation, "leave");

        left.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.ConversationsAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Rejoin_WhenTheMemberLeft_BringsThemBackWithTheWholeHistoryAndANotice()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;
        await ana.SendMessageAsync(conversation, "before");
        (await bob.PostToConversationAsync(conversation, "leave")).Dispose();
        await ana.SendMessageAsync(conversation, "while away");

        using var back = await bob.PostToConversationAsync(conversation, "rejoin");
        var page = await bob.MessagesAsync(conversation);

        back.StatusCode.Should().Be(HttpStatusCode.OK);
        ChatRequests.Texts(page).Where(text => !string.IsNullOrEmpty(text)).Should().Equal("before", "while away");
        ChatRequests.Notices(page).Should().Equal(("left", "bob", null), ("rejoined", "bob", null));
        (await bob.GetJsonAsync("/api/chat/conversations/left")).EnumerateArray().Should().BeEmpty();
        (await bob.ConversationsAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Remove_WhenTheCreatorRemovesAMember_EndsTheirAccessAndTheyCannotComeBackAlone()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;

        using var removed = await ana.PostToConversationAsync(conversation, $"members/{bob.UserId}/remove");
        using var back = await bob.PostToConversationAsync(conversation, "rejoin");
        using var read = await bob.Api.Client.GetAsync(new Uri($"/api/chat/conversations/{conversation}/messages", UriKind.Relative), Token);

        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        back.StatusCode.Should().Be(HttpStatusCode.NotFound);
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.GetJsonAsync("/api/chat/conversations/left")).EnumerateArray().Should().BeEmpty();
        ChatRequests.Notices(await ana.MessagesAsync(conversation)).Should().Equal(("removed", "ana", "bob"));
    }

    [Fact]
    public async Task Remove_InAConversationBetweenTwoPeople_Answers400AndKeepsBoth()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await ana.CreateConversationAsync(users: [bob.UserId]);

        using var removed = await ana.PostToConversationAsync(conversation, $"members/{bob.UserId}/remove");

        removed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bob.ConversationsAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Remove_WhenTheCallerDidNotStartTheConversation_Answers403()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;

        using var removed = await bob.PostToConversationAsync(conversation, $"members/{ana.UserId}/remove");

        removed.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        ChatRequests.Names((await bob.ConversationsAsync())[0].GetProperty("members")).Should().Equal("ana", "cleo");
    }

    [Fact]
    public async Task Remove_WhenTheCreatorRemovesThemself_Answers400()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;

        using var removed = await ana.PostToConversationAsync(conversation, $"members/{ana.UserId}/remove");

        removed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Invite_WhenAMemberInvitesAPersonAndAGroup_AddsTheirMembersWithANoticeEach()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;
        using var dan = await ShareTestSession.SignInAsync(factory, "dan");
        var eve = await factory.CreateUserAsync("eve");
        var neighbours = await factory.CreateGroupAsync("Neighbours", bob.UserId, eve);

        using var invited = await bob.PostToConversationAsync(conversation, "members", new { userIds = new[] { dan.UserId }, groupIds = new[] { neighbours } });

        invited.StatusCode.Should().Be(HttpStatusCode.OK);
        (await dan.ConversationsAsync()).Select(entry => entry.GetProperty("id").GetGuid()).Should().Equal(conversation);
        ChatRequests.Notices(await dan.MessagesAsync(conversation)).Order().Should().Equal(("invited", "bob", "dan"), ("invited", "bob", "eve"));
    }

    [Fact]
    public async Task Invite_WhenTheRemovedPersonIsInvitedAgain_BringsThemBack()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;
        (await ana.PostToConversationAsync(conversation, $"members/{bob.UserId}/remove")).Dispose();

        using var invited = await ana.PostToConversationAsync(conversation, "members", new { userIds = new[] { bob.UserId }, groupIds = Array.Empty<Guid>() });

        invited.StatusCode.Should().Be(HttpStatusCode.OK);
        (await bob.ConversationsAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Invite_WhenAnotherMemberInvitesBackSomeoneTheCreatorRemoved_Answers403()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;
        var cleo = await MemberIdAsync(ana, "cleo");
        (await ana.PostToConversationAsync(conversation, $"members/{cleo}/remove")).Dispose();

        using var invited = await bob.PostToConversationAsync(conversation, "members", new { userIds = new[] { cleo }, groupIds = Array.Empty<Guid>() });

        invited.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        ChatRequests.Names((await ana.ConversationsAsync())[0].GetProperty("members")).Should().Equal("bob");
    }

    [Fact]
    public async Task Invite_WhenAGroupHoldsSomeoneWhoWasRemoved_LeavesThemOut()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;
        var cleo = await MemberIdAsync(ana, "cleo");
        var eve = await factory.CreateUserAsync("eve");
        var neighbours = await factory.CreateGroupAsync("Neighbours", bob.UserId, cleo, eve);
        (await ana.PostToConversationAsync(conversation, $"members/{cleo}/remove")).Dispose();

        using var invited = await bob.PostToConversationAsync(conversation, "members", new { userIds = Array.Empty<Guid>(), groupIds = new[] { neighbours } });

        invited.StatusCode.Should().Be(HttpStatusCode.OK);
        ChatRequests.Names((await ana.ConversationsAsync())[0].GetProperty("members")).Order(StringComparer.Ordinal).Should().Equal("bob", "eve");
    }

    [Fact]
    public async Task Rejoin_WhenThePersonIsNoLongerInTheDirectoryOfAnyMember_Answers404()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:Directory"] = "SharedGroups" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var cleo = await factory.CreateUserAsync("cleo");
        var family = await factory.CreateGroupAsync("Family", ana.UserId, bob.UserId, cleo);
        var conversation = await ana.CreateConversationAsync(groups: [family], title: "Family");
        (await bob.PostToConversationAsync(conversation, "leave")).Dispose();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().GroupMembers
                .Where(member => member.GroupId == family && member.UserId == bob.UserId)
                .ExecuteDeleteAsync(Token);
        }

        using var back = await bob.PostToConversationAsync(conversation, "rejoin");

        back.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await bob.ConversationsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Invite_WhenTheConversationIsBetweenTwoPeople_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var cleo = await factory.CreateUserAsync("cleo");
        var conversation = await ana.CreateConversationAsync(users: [bob]);

        using var invited = await ana.PostToConversationAsync(conversation, "members", new { userIds = new[] { cleo }, groupIds = Array.Empty<Guid>() });

        invited.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Invite_WhenThePersonIsOutsideTheDirectory_Answers400()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:Directory"] = "SharedGroups" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var stranger = await factory.CreateUserAsync("stranger");
        var family = await factory.CreateGroupAsync("Family", ana.UserId, bob);
        var conversation = await ana.CreateConversationAsync(groups: [family], title: "Family");

        using var invited = await ana.PostToConversationAsync(conversation, "members", new { userIds = new[] { stranger }, groupIds = Array.Empty<Guid>() });

        invited.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("rejoin")]
    [InlineData("members")]
    [InlineData("members/{bob}/remove")]
    public async Task MembershipRoutes_WhenTheCallerIsNotAMember_Answer404(string action)
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;
        using var eve = await ShareTestSession.SignInAsync(factory, "eve");

        using var response = await eve.PostToConversationAsync(
            conversation, action.Replace("{bob}", bob.UserId.ToString(), StringComparison.Ordinal), new { userIds = new[] { eve.UserId }, groupIds = Array.Empty<Guid>() });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Events_WhenAMemberIsRemoved_TellThemTheNoticeIsAboutThem()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        using var _ = ana;
        using var __ = bob;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var stream = await bob.Api.Client.GetAsync(new Uri("/api/chat/events", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(timeout.Token));

        (await ana.PostToConversationAsync(conversation, $"members/{bob.UserId}/remove")).Dispose();
        var data = await ChatRequests.ReadEventAsync(reader, "message", timeout.Token);

        data.GetProperty("kind").GetString().Should().Be("removed");
        data.GetProperty("aboutMe").GetBoolean().Should().BeTrue();
        data.GetProperty("conversationId").GetGuid().Should().Be(conversation);
    }

    private static async Task<Guid> MemberIdAsync(ShareTestSession session, string displayName) =>
        (await session.ConversationsAsync())[0].GetProperty("members").EnumerateArray()
            .Single(member => string.Equals(member.GetProperty("displayName").GetString(), displayName, StringComparison.Ordinal))
            .GetProperty("id").GetGuid();

    // Ana starts a group conversation with Bob and Cleo. Cleo never signs in.
    private static async Task<(ShareTestSession Ana, ShareTestSession Bob, Guid Conversation)> GroupAsync(TidholdServerFactory factory)
    {
        var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var cleo = await factory.CreateUserAsync("cleo");
        var conversation = await ana.CreateConversationAsync(users: [bob.UserId, cleo], title: "Trip");
        return (ana, bob, conversation);
    }
}
