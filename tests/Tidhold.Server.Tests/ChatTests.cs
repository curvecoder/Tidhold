using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>Conversations between accounts and groups (ADR 0026).</summary>
public sealed class ChatTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateConversation_WithAUser_IsListedForBothWithTheOtherMember()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        var created = await CreateAsync(ana, users: [bob.UserId]);
        var listed = await ListAsync(bob);

        listed.Should().ContainSingle();
        listed[0].GetProperty("id").GetGuid().Should().Be(created);
        listed[0].GetProperty("members").EnumerateArray().Select(member => member.GetProperty("displayName").GetString()).Should().Equal("ana");
    }

    [Fact]
    public async Task CreateConversation_WhenADirectOneExists_ReturnsTheSameConversation()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        var first = await CreateAsync(ana, users: [bob.UserId]);
        var second = await CreateAsync(bob, users: [ana.UserId]);

        second.Should().Be(first);
    }

    [Fact]
    public async Task CreateConversation_WithAGroupOfTheCaller_AddsItsActiveMembers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var gone = await factory.CreateUserAsync("gone");
        await factory.DisableAsync(gone);
        var family = await factory.CreateGroupAsync("Family", ana.UserId, bob, gone);

        await CreateAsync(ana, groups: [family], title: "Family");
        var listed = await ListAsync(ana);

        listed[0].GetProperty("title").GetString().Should().Be("Family");
        listed[0].GetProperty("members").EnumerateArray().Select(member => member.GetProperty("displayName").GetString()).Should().Equal("bob");
    }

    [Fact]
    public async Task CreateConversation_WithAGroupTheCallerIsNotIn_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var others = await factory.CreateGroupAsync("Others", bob);

        using var response = await ana.Api.PostAsync("/api/chat/conversations", new { userIds = Array.Empty<Guid>(), groupIds = new[] { others } }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateConversation_WithADisabledOrUnknownUserOrNobody_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var gone = await factory.CreateUserAsync("gone");
        await factory.DisableAsync(gone);

        foreach (var users in new[] { new[] { gone }, [Guid.NewGuid()], [], [ana.UserId] })
        {
            using var response = await ana.Api.PostAsync("/api/chat/conversations", new { userIds = users, groupIds = Array.Empty<Guid>() }, Token);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task CreateConversation_WithMoreMembersThanAllowed_Answers400()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:MaximumMembers"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var cleo = await factory.CreateUserAsync("cleo");

        using var response = await ana.Api.PostAsync("/api/chat/conversations", new { userIds = new[] { bob, cleo }, groupIds = Array.Empty<Guid>() }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PostMessage_WhenMember_IsReadByTheOthersAndCountsAsUnreadUntilRead()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);

        await SendAsync(ana, conversation, "  Dinner at eight?  ");
        var unread = (await ListAsync(bob))[0].GetProperty("unread").GetInt32();
        var messages = await MessagesAsync(bob, conversation);
        using var read = await bob.Api.PostAsync($"/api/chat/conversations/{conversation}/read", null, Token);
        var after = (await ListAsync(bob))[0].GetProperty("unread").GetInt32();

        unread.Should().Be(1);
        messages.GetProperty("messages")[0].GetProperty("text").GetString().Should().Be("Dinner at eight?");
        messages.GetProperty("messages")[0].GetProperty("authorName").GetString().Should().Be("ana");
        messages.GetProperty("messages")[0].GetProperty("mine").GetBoolean().Should().BeFalse();
        read.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.Should().Be(0);
        (await ListAsync(ana))[0].GetProperty("unread").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Conversation_WhenNotAMember_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var eve = await ShareTestSession.SignInAsync(factory, "eve");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);

        using var post = await eve.Api.PostAsync($"/api/chat/conversations/{conversation}/messages", new { text = "hi" }, Token);
        using var get = await eve.Api.Client.GetAsync(new Uri($"/api/chat/conversations/{conversation}/messages", UriKind.Relative), Token);

        post.StatusCode.Should().Be(HttpStatusCode.NotFound);
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ListAsync(eve)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345678901")]
    public async Task PostMessage_WhenEmptyOrTooLong_Answers400(string text)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:MessageMaximumLength"] = "10" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var conversation = await CreateAsync(ana, users: [bob]);

        using var response = await ana.Api.PostAsync($"/api/chat/conversations/{conversation}/messages", new { text }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Messages_WhenMoreThanAPage_ReturnTheLatestPageThenTheOlderOnes()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:PageSize"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var conversation = await CreateAsync(ana, users: [bob]);
        foreach (var text in new[] { "one", "two", "three" })
        {
            await SendAsync(ana, conversation, text);
        }

        var latest = await MessagesAsync(ana, conversation);
        var oldest = latest.GetProperty("messages")[0].GetProperty("id").GetInt64();
        var older = await MessagesAsync(ana, conversation, oldest);

        Texts(latest).Should().Equal("two", "three");
        latest.GetProperty("hasMore").GetBoolean().Should().BeTrue();
        Texts(older).Should().Equal("one");
        older.GetProperty("hasMore").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Hide_WhenAMemberHidesIt_LeavesTheirListUntilTheNextMessage()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);
        await SendAsync(bob, conversation, "first");

        using var hidden = await ana.Api.PostAsync($"/api/chat/conversations/{conversation}/hide", null, Token);
        var anaList = await ListAsync(ana);
        var bobList = await ListAsync(bob);
        await SendAsync(bob, conversation, "second");
        var anaListAfter = await ListAsync(ana);

        hidden.StatusCode.Should().Be(HttpStatusCode.NoContent);
        anaList.Should().BeEmpty();
        bobList.Should().ContainSingle();
        anaListAfter.Should().ContainSingle();
        anaListAfter[0].GetProperty("unread").GetInt32().Should().Be(1, "hiding marks the earlier messages as read");
        Texts(await MessagesAsync(ana, conversation)).Should().Equal("first", "second");
    }

    [Fact]
    public async Task Hide_WhenNotAMember_Answers404()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var eve = await ShareTestSession.SignInAsync(factory, "eve");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);

        using var hidden = await eve.Api.PostAsync($"/api/chat/conversations/{conversation}/hide", null, Token);

        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateConversation_WhenTheDirectOneIsHidden_ShowsItAgain()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);
        (await ana.Api.PostAsync($"/api/chat/conversations/{conversation}/hide", null, Token)).Dispose();

        var again = await CreateAsync(ana, users: [bob.UserId]);

        again.Should().Be(conversation);
        (await ListAsync(ana)).Should().ContainSingle();
    }

    [Fact]
    public async Task Membership_WhenAMemberTriesToLeave_IsNotARoute()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);

        using var left = await ana.Api.DeleteAsync($"/api/chat/conversations/{conversation}/membership", Token);

        left.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        (await ListAsync(ana)).Should().ContainSingle();
    }

    [Fact]
    public async Task DeleteUser_WhenTheyWroteMessages_KeepsTheMessagesWithoutAnAuthor()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        using (var bobSession = await ApiSession.StartAsync(factory, Token))
        {
            (await bobSession.SignInAsync("bob", AccountSeeder.Password, Token)).Dispose();
            var conversation = await CreateAsync(ana, users: [bob]);
            using var sent = await bobSession.PostAsync($"/api/chat/conversations/{conversation}/messages", new { text = "bye" }, Token);
            sent.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
            (await users.DeleteAsync(await factory.FindUserAsync("bob"))).Succeeded.Should().BeTrue();
        }

        var listed = await ListAsync(ana);
        var message = (await MessagesAsync(ana, listed[0].GetProperty("id").GetGuid())).GetProperty("messages")[0];

        listed[0].GetProperty("members").EnumerateArray().Should().BeEmpty();
        message.GetProperty("text").GetString().Should().Be("bye");
        message.GetProperty("authorName").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Events_WhenAMessageIsPosted_StreamItToTheOtherMembers()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        using var stream = await bob.Api.Client.GetAsync(new Uri("/api/chat/events", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(timeout.Token));
        await SendAsync(ana, conversation, "Are you there?");
        var data = await ReadEventAsync(reader, "message", timeout.Token);

        stream.Content.Headers.ContentType.Should().NotBeNull();
        stream.Content.Headers.ContentType.MediaType.Should().Be("text/event-stream");
        data.GetProperty("conversationId").GetGuid().Should().Be(conversation);
        data.GetProperty("text").GetString().Should().Be("Are you there?");
        data.GetProperty("mine").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Events_WhenTheAccountIsDisabledWhileStreaming_EndsTheStreamWithoutTheMessage()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00",
            ["Tidhold:Chat:KeepAliveInterval"] = "00:00:01",
        });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        var conversation = await CreateAsync(ana, users: [bob.UserId]);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var stream = await bob.Api.Client.GetAsync(new Uri("/api/chat/events", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(timeout.Token));
        await reader.ReadLineAsync(timeout.Token);

        await factory.DisableAsync(bob.UserId);
        await SendAsync(ana, conversation, "secret plans");
        var rest = await reader.ReadToEndAsync(timeout.Token);

        rest.Should().NotContain("secret plans");
    }

    [Fact]
    public async Task List_WhenThereAreMoreConversationsThanListed_ReturnsTheMostRecentOnes()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:MaximumListedConversations"] = "2" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        var ids = new List<Guid>();
        foreach (var title in new[] { "one", "two", "three" })
        {
            var id = await CreateAsync(ana, users: [bob], title: title);
            await SendAsync(ana, id, title);
            ids.Add(id);
        }

        var listed = await ListAsync(ana);

        listed.Select(entry => entry.GetProperty("title").GetString()).Should().Equal("three", "two");
    }

    [Fact]
    public void Start_WhenTheMessageLimitDoesNotFitInTheRequestBodyLimit_FailsNamingTheSetting()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Chat:MessageMaximumLength"] = "20000",
            ["Tidhold:Chat:RequestBodyLimit"] = "32768",
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain("Tidhold:Chat:RequestBodyLimit");
    }

    [Fact]
    public async Task State_WhenChatIsOn_ListsItInTheModules()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        var state = await ana.Api.GetStateAsync(Token);

        state.GetProperty("modules").EnumerateArray().Select(module => module.GetString()).Should().Contain("chat");
    }

    [Fact]
    public async Task Chat_WhenSwitchedOff_HasNoRoutesAndIsNotInTheModules()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:Enabled"] = "false" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.Client.GetAsync(new Uri("/api/chat/conversations", UriKind.Relative), Token);
        var state = await ana.Api.GetStateAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        state.GetProperty("modules").EnumerateArray().Select(module => module.GetString()).Should().NotContain("chat");
    }

    private static async Task<Guid> CreateAsync(ShareTestSession session, Guid[]? users = null, Guid[]? groups = null, string? title = null)
    {
        using var response = await session.Api.PostAsync("/api/chat/conversations", new { title, userIds = users ?? [], groupIds = groups ?? [] }, Token);
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task SendAsync(ShareTestSession session, Guid conversation, string text)
    {
        using var response = await session.Api.PostAsync($"/api/chat/conversations/{conversation}/messages", new { text }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task<JsonElement[]> ListAsync(ShareTestSession session) =>
        [.. (await session.GetJsonAsync("/api/chat/conversations")).EnumerateArray()];

    private static Task<JsonElement> MessagesAsync(ShareTestSession session, Guid conversation, long? before = null) =>
        session.GetJsonAsync($"/api/chat/conversations/{conversation}/messages{(before is { } id ? $"?before={id}" : string.Empty)}");

    private static string?[] Texts(JsonElement page) => [.. page.GetProperty("messages").EnumerateArray().Select(message => message.GetProperty("text").GetString())];

    private static async Task<JsonElement> ReadEventAsync(StreamReader reader, string name, CancellationToken cancellationToken)
    {
        var current = string.Empty;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.StartsWith("event: ", StringComparison.Ordinal))
            {
                current = line["event: ".Length..];
            }
            else if (line.StartsWith("data: ", StringComparison.Ordinal) && string.Equals(current, name, StringComparison.Ordinal))
            {
                using var json = JsonDocument.Parse(line["data: ".Length..]);
                return json.RootElement.Clone();
            }
        }

        throw new InvalidOperationException($"The stream ended before a {name} event.");
    }
}
