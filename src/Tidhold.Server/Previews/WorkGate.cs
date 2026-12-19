namespace Tidhold.Server.Previews;

/// <summary>
/// Bounds the costly jobs run at once and the requests waiting for one, so that a folder of 500 photos opened on a phone
/// cannot exhaust the memory of a small container (ADR 0011). One gate exists per kind of job.
/// </summary>
internal sealed class WorkGate(int maximumConcurrent, int maximumWaiting) : IDisposable
{
    private readonly SemaphoreSlim _slots = new(maximumConcurrent, maximumConcurrent);
    private int _waiting;

    /// <summary>A slot to release when the thumbnail is made, or null at once when too many requests wait already.</summary>
    public async Task<IDisposable?> EnterAsync(CancellationToken cancellationToken)
    {
        if (await _slots.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return new Slot(_slots);
        }

        if (Interlocked.Increment(ref _waiting) > maximumWaiting)
        {
            Interlocked.Decrement(ref _waiting);
            return null;
        }

        try
        {
            await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _waiting);
        }

        return new Slot(_slots);
    }

    public void Dispose() => _slots.Dispose();

    private sealed class Slot(SemaphoreSlim slots) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                slots.Release();
            }
        }
    }
}
