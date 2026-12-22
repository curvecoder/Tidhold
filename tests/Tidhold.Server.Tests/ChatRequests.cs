using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>The chat requests the chat tests make, as the interface makes them.</summary>
internal static class ChatRequests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<Guid> CreateConversationAsync(this ShareTestSession session, Guid[]? users = null, Guid[]? groups = null, string? title = null)
    {
        using var response = await session.Api.PostAsync("/api/chat/conversations", new { title, userIds = users ?? [], groupIds = groups ?? [] }, Token);
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return json.RootElement.GetProperty("id").GetGuid();
    }

    public static async Task SendMessageAsync(this ShareTestSession session, Guid conversation, string text)
    {
        using var response = await session.Api.PostAsync($"/api/chat/conversations/{conversation}/messages", new { text }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    public static async Task<JsonElement[]> ConversationsAsync(this ShareTestSession session) =>
        [.. (await session.GetJsonAsync("/api/chat/conversations")).EnumerateArray()];

    public static async Task<JsonElement[]> HiddenConversationsAsync(this ShareTestSession session) =>
        [.. (await session.GetJsonAsync("/api/chat/conversations/hidden")).EnumerateArray()];

    public static Task<JsonElement> MessagesAsync(this ShareTestSession session, Guid conversation, long? before = null) =>
        session.GetJsonAsync($"/api/chat/conversations/{conversation}/messages{(before is { } id ? $"?before={id}" : string.Empty)}");

    public static string?[] Texts(JsonElement page) => [.. page.GetProperty("messages").EnumerateArray().Select(message => message.GetProperty("text").GetString())];

    /// <summary>The notices of a page of messages, each as its kind, author and subject.</summary>
    public static (string? Kind, string? Author, string? Subject)[] Notices(JsonElement page) =>
    [
        .. page.GetProperty("messages").EnumerateArray()
            .Where(message => !string.Equals(message.GetProperty("kind").GetString(), "text", StringComparison.Ordinal))
            .Select(message => (message.GetProperty("kind").GetString(), message.GetProperty("authorName").GetString(), message.GetProperty("subjectName").GetString())),
    ];

    public static Task<HttpResponseMessage> PostToConversationAsync(this ShareTestSession session, Guid conversation, string action, object? body = null) =>
        session.Api.PostAsync($"/api/chat/conversations/{conversation}/{action}", body, Token);

    public static Task<HttpResponseMessage> PutJsonAsync(this ShareTestSession session, string path, object body) =>
        session.Api.SendContentAsync(HttpMethod.Put, path, JsonContent.Create(body), Token);

    public static string?[] Names(JsonElement people) => [.. people.EnumerateArray().Select(person => person.GetProperty("displayName").GetString())];

    /// <summary>The data of the next event named <paramref name="name"/> on a stream of server-sent events.</summary>
    public static async Task<JsonElement> ReadEventAsync(StreamReader reader, string name, CancellationToken cancellationToken)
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
