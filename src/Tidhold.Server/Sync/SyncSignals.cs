using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Sync;

/// <summary>
/// Tells the open streams of an account that its files changed, in memory (ADR 0059). A signal says nothing of what changed:
/// the client reads the journal, which holds what a cut stream would have missed.
/// </summary>
internal sealed class SyncSignals(IOptions<SyncOptions> options)
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Subscription, bool>> _streams = new();

    /// <summary>
    /// Opens a stream on what changes in <paramref name="spaceFolder"/> of an account, or returns null when the account holds
    /// the most streams allowed.
    /// </summary>
    public Subscription? Subscribe(Guid ownerId, string spaceFolder)
    {
        var streams = _streams.GetOrAdd(ownerId, _ => new ConcurrentDictionary<Subscription, bool>());

        // Two devices connecting at the same moment may both pass the count. One stream too many is harmless.
        if (streams.Count >= options.Value.MaximumStreamsPerAccount)
        {
            return null;
        }

        // One waiting signal is enough: it already sends the client to the journal.
        var channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        var subscription = new Subscription(this, ownerId, spaceFolder, channel);
        streams[subscription] = true;
        return subscription;
    }

    /// <summary>Signals a change at <paramref name="homePaths"/> to the streams that may know of one of them.</summary>
    public void Changed(Guid ownerId, IReadOnlyCollection<string> homePaths)
    {
        if (!_streams.TryGetValue(ownerId, out var streams))
        {
            return;
        }

        foreach (var subscription in streams.Keys.Where(stream => homePaths.Any(path => SyncPaths.BelowSpace(path, stream.SpaceFolder) is not null)))
        {
            subscription.Signal();
        }
    }

    private void Remove(Subscription subscription)
    {
        if (_streams.TryGetValue(subscription.OwnerId, out var streams))
        {
            streams.TryRemove(subscription, out _);
        }
    }

    /// <summary>One open stream. Disposing it stops the signals.</summary>
    internal sealed class Subscription(SyncSignals owner, Guid ownerId, string spaceFolder, Channel<bool> channel) : IDisposable
    {
        public Guid OwnerId { get; } = ownerId;

        public string SpaceFolder { get; } = spaceFolder;

        public ChannelReader<bool> Reader => channel.Reader;

        public void Signal() => channel.Writer.TryWrite(true);

        public void Dispose()
        {
            channel.Writer.TryComplete();
            owner.Remove(this);
        }
    }
}
