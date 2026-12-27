using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>
/// Tells the open streams of an account that its files changed, in memory (ADR 0059). A signal says nothing of what changed:
/// the client reads the journal, which holds what a cut stream would have missed.
/// </summary>
internal sealed class SyncSignals(IOptions<SyncOptions> options)
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Subscription, bool>> _streams = new();

    /// <summary>
    /// Opens a stream on what changes in a space, or returns null when the account that listens holds the most streams allowed.
    /// Those of a guest count for the guest: they must not take the places of the owner.
    /// </summary>
    public Subscription? Subscribe(FileAccessGrant root)
    {
        // Two devices connecting at the same moment may both pass the count. One stream too many is harmless.
        if (_streams.Values.Sum(open => open.Keys.Count(stream => stream.Root.UserId == root.UserId)) >= options.Value.MaximumStreamsPerAccount)
        {
            return null;
        }

        var streams = _streams.GetOrAdd(root.OwnerId, _ => new ConcurrentDictionary<Subscription, bool>());

        // One waiting signal is enough: it already sends the client to the journal.
        var channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        var subscription = new Subscription(this, root, channel);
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

        foreach (var subscription in streams.Keys.Where(stream => homePaths.Any(path => SyncPaths.SeenFrom(stream.Root, path) is not null)))
        {
            subscription.Signal();
        }
    }

    private void Remove(Subscription subscription)
    {
        if (_streams.TryGetValue(subscription.Root.OwnerId, out var streams))
        {
            streams.TryRemove(subscription, out _);
        }
    }

    /// <summary>One open stream. Disposing it stops the signals.</summary>
    internal sealed class Subscription(SyncSignals owner, FileAccessGrant root, Channel<bool> channel) : IDisposable
    {
        /// <summary>The space it listens to, and who listens.</summary>
        public FileAccessGrant Root { get; } = root;

        public ChannelReader<bool> Reader => channel.Reader;

        public void Signal() => channel.Writer.TryWrite(true);

        public void Dispose()
        {
            channel.Writer.TryComplete();
            owner.Remove(this);
        }
    }
}
