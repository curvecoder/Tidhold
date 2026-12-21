using System.Collections.Concurrent;

namespace Tidhold.Server.Files;

/// <summary>Counts the uploads each user runs, so that one account cannot open enough of them to exhaust the server.</summary>
internal sealed class UploadSlots
{
    private readonly ConcurrentDictionary<Guid, int> _running = new();

    /// <summary>Takes a slot for <paramref name="userId"/>. Dispose the result to give it back.</summary>
    /// <returns>The slot, or null when the user already runs <paramref name="maximum"/> uploads.</returns>
    public IDisposable? TryTake(Guid userId, int maximum)
    {
        while (true)
        {
            var current = _running.GetOrAdd(userId, 0);
            if (current >= maximum)
            {
                return null;
            }

            if (_running.TryUpdate(userId, current + 1, current))
            {
                return new Slot(this, userId);
            }
        }
    }

    private void Release(Guid userId)
    {
        while (true)
        {
            var current = _running[userId];
            if (current <= 1 ? _running.TryRemove(new KeyValuePair<Guid, int>(userId, current)) : _running.TryUpdate(userId, current - 1, current))
            {
                return;
            }
        }
    }

    private sealed class Slot(UploadSlots owner, Guid userId) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Release(userId);
            }
        }
    }
}
