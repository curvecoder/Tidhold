using System.Collections.Concurrent;

namespace Tidhold.Server.Files;

/// <summary>Wakes the move worker when a move is asked for, and stops the copy of a move an administrator cancelled.</summary>
internal sealed class HomeMoveQueue : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);
    private readonly Lock _gate = new();
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _running = new();

    /// <summary>Tells the worker a move is waiting, without waiting for its next poll.</summary>
    public void Notify()
    {
        // At most one pending signal: the worker takes every queued move once woken. Only this method raises the count, so
        // checking it under the lock is enough to never release past the maximum.
        lock (_gate)
        {
            if (_signal.CurrentCount == 0)
            {
                _signal.Release();
            }
        }
    }

    /// <summary>Waits until a move is asked for.</summary>
    public Task WaitAsync(CancellationToken cancellationToken) => _signal.WaitAsync(cancellationToken);

    /// <summary>Returns the token that stops the copy of <paramref name="moveId"/> when the server stops or the move is cancelled.</summary>
    public CancellationTokenSource Register(Guid moveId, CancellationToken stopping)
    {
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        _running[moveId] = cancel;
        return cancel;
    }

    public void Unregister(Guid moveId)
    {
        lock (_gate)
        {
            _running.TryRemove(moveId, out _);
        }
    }

    /// <summary>Stops the copy of <paramref name="moveId"/> if it is running in this process.</summary>
    public void Cancel(Guid moveId)
    {
        // Under the lock of Unregister, which the worker calls before it disposes the source.
        lock (_gate)
        {
            if (_running.TryGetValue(moveId, out var cancel))
            {
                cancel.Cancel();
            }
        }
    }

    public void Dispose() => _signal.Dispose();
}
