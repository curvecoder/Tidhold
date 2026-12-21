using Tidhold.Server.Settings;

namespace Tidhold.Server.Chat;

/// <summary>Settings of the chat module (ADR 0026).</summary>
[AppliesAtOnce]
internal sealed class ChatOptions
{
    public const string SectionName = "Tidhold:Chat";

    /// <summary>Whether the module runs: switched off, it maps no route and the interface hides it.</summary>
    [ReadAtStart]
    public bool Enabled { get; init; } = true;

    /// <summary>Most characters of a message, spaces at both ends removed.</summary>
    public int MessageMaximumLength { get; init; } = 4000;

    /// <summary>Most characters of the name of a conversation.</summary>
    public int TitleMaximumLength { get; init; } = 100;

    /// <summary>Most accounts in a conversation, its creator included.</summary>
    public int MaximumMembers { get; init; } = 50;

    /// <summary>Messages returned by one request, newest first in the database and oldest first in the answer.</summary>
    public int PageSize { get; init; } = 50;

    /// <summary>
    /// Time after which the server closes a stream of events; the interface opens a new one at once, which checks the session
    /// again, so a revoked session stops receiving messages within this time.
    /// </summary>
    public TimeSpan StreamLifetime { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Time between two empty events on an idle stream, below the read timeout of the proxies in front (60 s for nginx).</summary>
    public TimeSpan KeepAliveInterval { get; init; } = TimeSpan.FromSeconds(25);

    /// <summary>Streams one account may hold open at once, one per open tab or device.</summary>
    public int MaximumStreamsPerUser { get; init; } = 4;

    /// <summary>Most conversations listed, those with the latest messages first.</summary>
    public int MaximumListedConversations { get; init; } = 200;

    /// <summary>
    /// Largest request body the chat accepts, in bytes. A message in JSON can take up to six bytes per character, so this
    /// must hold <see cref="MessageMaximumLength"/> six times over.
    /// </summary>
    [ReadAtStart]
    public long RequestBodyLimit { get; init; } = 32 * 1024;

    /// <summary>Events kept for a stream that reads slowly; older ones are dropped and the interface reloads the conversation.</summary>
    public int StreamBufferSize { get; init; } = 100;
}
