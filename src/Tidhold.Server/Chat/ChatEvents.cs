using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Chat;

/// <summary>
/// Hands new messages to the open event streams of their members, in memory: one process serves every stream, so nothing
/// needs a message broker (ADR 0026).
/// </summary>
internal sealed class ChatEvents(IOptions<ChatOptions> options)
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Subscription, bool>> _streams = new();

    /// <summary>Opens a stream for <paramref name="userId"/>, or returns null when the account holds the most streams allowed.</summary>
    public Subscription? Subscribe(Guid userId)
    {
        var limits = options.Value;
        var streams = _streams.GetOrAdd(userId, _ => new ConcurrentDictionary<Subscription, bool>());

        // Two tabs opening at the same moment may both pass the count. One stream too many is harmless.
        if (streams.Count >= limits.MaximumStreamsPerUser)
        {
            return null;
        }

        var subscription = new Subscription(this, userId, Channel.CreateBounded<ChatMessageView>(new BoundedChannelOptions(limits.StreamBufferSize)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        }));
        streams[subscription] = true;
        return subscription;
    }

    /// <summary>Sends a message to every open stream of the members, each seeing whether they wrote it or it is about them.</summary>
    public void Publish(IEnumerable<Guid> members, ChatMessageView message, Guid authorId, Guid? subjectId)
    {
        foreach (var member in members)
        {
            if (!_streams.TryGetValue(member, out var streams))
            {
                continue;
            }

            var view = message with { Mine = member == authorId, AboutMe = member == subjectId };
            foreach (var subscription in streams.Keys)
            {
                subscription.Writer.TryWrite(view);
            }
        }
    }

    /// <summary>Whether the account has a page of Tidhold open that receives messages as they come.</summary>
    public bool IsListening(Guid userId) => _streams.TryGetValue(userId, out var streams) && !streams.IsEmpty;

    private void Remove(Subscription subscription)
    {
        if (_streams.TryGetValue(subscription.UserId, out var streams))
        {
            streams.TryRemove(subscription, out _);
        }
    }

    /// <summary>One open stream. Disposing it stops the deliveries.</summary>
    internal sealed class Subscription(ChatEvents owner, Guid userId, Channel<ChatMessageView> channel) : IDisposable
    {
        public Guid UserId { get; } = userId;

        public ChannelReader<ChatMessageView> Reader => channel.Reader;

        internal ChannelWriter<ChatMessageView> Writer => channel.Writer;

        public void Dispose()
        {
            channel.Writer.TryComplete();
            owner.Remove(this);
        }
    }
}
