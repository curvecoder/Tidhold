using Tidhold.Server.Settings;

namespace Tidhold.Server.Chat;

/// <summary>Settings of the chat module (ADR 0026).</summary>
[AppliesAtOnce]
internal sealed class ChatOptions
{
    public const string SectionName = "Tidhold:Chat";

    /// <summary>Longest retention accepted, ten years: a longer one is better written as 0, which keeps every message.</summary>
    public const int MaximumRetentionDays = 3650;

    /// <summary>Shortest time between two passes of the retention: a shorter one would only keep the database busy.</summary>
    public static readonly TimeSpan MinimumRetentionInterval = TimeSpan.FromMinutes(1);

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
    /// Time after which the server closes a stream of events. The interface opens a new one at once, which checks the session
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

    /// <summary>Events kept for a stream that reads slowly. Older ones are dropped and the interface reloads the conversation.</summary>
    public int StreamBufferSize { get; init; } = 100;

    /// <summary>
    /// Days a message is kept before the server deletes it. 0, the default, keeps every message: no one else can delete a
    /// message, not even its author (ADR 0036).
    /// </summary>
    public int RetentionDays { get; init; }

    /// <summary>Most messages deleted in one statement, so that a long backlog never holds the database for long.</summary>
    public int RetentionBatchSize { get; init; } = 1000;

    /// <summary>Time between two passes that delete the messages older than <see cref="RetentionDays"/>.</summary>
    [ReadAtStart]
    [WaitedFor]
    public TimeSpan RetentionInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Who each account may write to: every active account, or only the people sharing at least one group with it. The same
    /// rule decides whose presence an account sees (ADR 0038).
    /// </summary>
    public ChatDirectoryScope Directory { get; init; } = ChatDirectoryScope.Everyone;

    /// <summary>Most people listed to choose from, in the order of their names.</summary>
    public int MaximumListedPeople { get; init; } = 500;

    /// <summary>Time since the last sign of life of a page within which its account shows as online.</summary>
    public TimeSpan PresenceOnlineWindow { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Time since the last sign of life within which an account shows as away. Older, it shows as offline.</summary>
    public TimeSpan PresenceAwayWindow { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Time between two signs of life of a visible page, shorter than <see cref="PresenceOnlineWindow"/>.</summary>
    public TimeSpan PresenceHeartbeatInterval { get; init; } = TimeSpan.FromMinutes(1);
}

/// <summary>Who the chat lists to an account as people it may write to (ADR 0038).</summary>
internal enum ChatDirectoryScope
{
    /// <summary>Every active account of the instance.</summary>
    Everyone,

    /// <summary>The active accounts sharing at least one group with the caller.</summary>
    SharedGroups,
}
