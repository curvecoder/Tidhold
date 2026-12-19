namespace Tidhold.Server.Files;

/// <summary>
/// Writes in progress per home owner, held from the access check to the end of the request (ADR 0013). A move blocks the
/// owner's home and waits for these writes before copying: an upload authorised before the move would otherwise publish
/// its file into the old folder after the copy.
/// </summary>
internal sealed class HomeWriteLeases
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, int> _running = [];
    private readonly Dictionary<Guid, TaskCompletionSource> _blocked = [];

    /// <summary>Counts a write in the home of <paramref name="ownerId"/>, or returns null when a move blocked it.</summary>
    public IDisposable? TryEnter(Guid ownerId)
    {
        lock (_gate)
        {
            if (_blocked.ContainsKey(ownerId))
            {
                return null;
            }

            _running[ownerId] = _running.GetValueOrDefault(ownerId) + 1;
            return new Lease(this, ownerId);
        }
    }

    /// <summary>Refuses new writes in the home of <paramref name="ownerId"/> and waits until the running ones end.</summary>
    public Task BlockAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _blocked[ownerId] = drained;
            if (!_running.ContainsKey(ownerId))
            {
                drained.TrySetResult();
            }

            return drained.Task.WaitAsync(cancellationToken);
        }
    }

    /// <summary>Lets writes in the home of <paramref name="ownerId"/> run again.</summary>
    public void Unblock(Guid ownerId)
    {
        lock (_gate)
        {
            _blocked.Remove(ownerId);
        }
    }

    private void Leave(Guid ownerId)
    {
        lock (_gate)
        {
            var left = _running[ownerId] - 1;
            if (left > 0)
            {
                _running[ownerId] = left;
                return;
            }

            _running.Remove(ownerId);
            if (_blocked.TryGetValue(ownerId, out var drained))
            {
                drained.TrySetResult();
            }
        }
    }

    private sealed class Lease(HomeWriteLeases leases, Guid ownerId) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                leases.Leave(ownerId);
            }
        }
    }
}
