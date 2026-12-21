using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Chat;

/// <summary>
/// When each account's pages last gave a sign of life, kept in memory: one process serves every page, and a restart only
/// shows everyone offline until their pages send the next one (ADR 0038).
/// </summary>
internal sealed class ChatPresence(IOptions<ChatOptions> options, TimeProvider time)
{
    /// <summary>A page of the account was visible within <see cref="ChatOptions.PresenceOnlineWindow"/>.</summary>
    public const string Online = "online";

    /// <summary>The last sign of life is older, but within <see cref="ChatOptions.PresenceAwayWindow"/>.</summary>
    public const string Away = "away";

    public const string Offline = "offline";

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastSeen = new();

    public void Seen(Guid userId) => _lastSeen[userId] = time.GetUtcNow();

    /// <summary>The presence shown to others, or null when the account hides it.</summary>
    public string? Of(Guid userId, bool hidden)
    {
        if (hidden)
        {
            return null;
        }

        if (!_lastSeen.TryGetValue(userId, out var seen))
        {
            return Offline;
        }

        var limits = options.Value;
        var elapsed = time.GetUtcNow() - seen;
        if (elapsed <= limits.PresenceOnlineWindow)
        {
            return Online;
        }

        return elapsed <= limits.PresenceAwayWindow ? Away : Offline;
    }
}
