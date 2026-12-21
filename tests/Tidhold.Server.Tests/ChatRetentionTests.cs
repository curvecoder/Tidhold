using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Chat;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>Removal of old chat messages, only by the retention an administrator sets (ADR 0036).</summary>
public sealed class ChatRetentionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PurgeExpired_WhenARetentionIsSet_DeletesTheOlderMessagesInBatchesAndKeepsTheConversation()
    {
        using var factory = new TidholdServerFactory(Settings(retentionDays: 7, batchSize: 1));
        var conversation = await StartConversationAsync(factory);
        await SeedAsync(factory, conversation, ("old one", 30), ("old two", 10), ("old three", 8), ("recent", 1));

        await PurgeAsync(factory);

        (await TextsAsync(factory)).Should().Equal("recent");
        await using var scope = factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Conversations.CountAsync(Token)).Should().Be(1);
    }

    [Fact]
    public async Task PurgeExpired_WhenTheRetentionIsZero_KeepsEveryMessage()
    {
        using var factory = new TidholdServerFactory(Settings(retentionDays: 0, batchSize: 1));
        var conversation = await StartConversationAsync(factory);
        await SeedAsync(factory, conversation, ("ten years ago", 3650), ("today", 0));

        await PurgeAsync(factory);

        (await TextsAsync(factory)).Should().Equal("ten years ago", "today");
    }

    [Theory]
    [InlineData("RetentionDays", "-1")]
    [InlineData("RetentionBatchSize", "0")]
    [InlineData("RetentionInterval", "00:00:10")]
    public void Start_WhenARetentionSettingIsOutOfRange_FailsNamingIt(string name, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [$"Tidhold:Chat:{name}"] = value });

        var start = () => factory.Services;

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain($"Tidhold:Chat:{name}");
    }

    private static Dictionary<string, string> Settings(int retentionDays, int batchSize) => new(StringComparer.Ordinal)
    {
        ["Tidhold:Chat:RetentionDays"] = retentionDays.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["Tidhold:Chat:RetentionBatchSize"] = batchSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static async Task<Guid> StartConversationAsync(TidholdServerFactory factory)
    {
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var bob = await factory.CreateUserAsync("bob");
        using var response = await ana.Api.PostAsync("/api/chat/conversations", new { userIds = new[] { bob }, groupIds = Array.Empty<Guid>() }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task SeedAsync(TidholdServerFactory factory, Guid conversation, params (string Text, int DaysAgo)[] messages)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var now = DateTimeOffset.UtcNow;
        database.ChatMessages.AddRange(messages.Select(message => new ChatMessage
        {
            ConversationId = conversation,
            Text = message.Text,
            SentAt = now.AddDays(-message.DaysAgo),
        }));
        await database.SaveChangesAsync(Token);
    }

    private static async Task PurgeAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ChatRetention>().PurgeExpiredAsync(Token);
    }

    private static async Task<List<string>> TextsAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ChatMessages
            .OrderBy(message => message.Id)
            .Select(message => message.Text)
            .ToListAsync(Token);
    }
}
