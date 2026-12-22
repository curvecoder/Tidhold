namespace Tidhold.Server.Data;

/// <summary>
/// A value read from the database once and kept in memory, for data checked on every request such as the block list. A
/// change made through the server calls <see cref="Invalidate"/>, and the next read loads the value again.
/// </summary>
internal sealed class DatabaseSnapshot<T>(Func<CancellationToken, Task<T>> read) : IDisposable
    where T : class
{
    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile Snapshot? _snapshot;
    private int _generation;

    public async ValueTask<T> GetAsync(CancellationToken cancellationToken) =>
        Current() ?? await LoadAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Called after the database changed. Called after the commit, so a later read sees the change.</summary>
    public void Invalidate() => Interlocked.Increment(ref _generation);

    public void Dispose() => _loading.Dispose();

    // A snapshot is used only while no change happened since its generation was read, which was before its query. A load
    // that overlaps a change therefore never hides the change: its snapshot is outdated as soon as it is stored.
    private T? Current() => _snapshot is { } snapshot && snapshot.Generation == Volatile.Read(ref _generation) ? snapshot.Value : null;

    private async Task<T> LoadAsync(CancellationToken cancellationToken)
    {
        await _loading.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Current() is { } loaded)
            {
                return loaded;
            }

            var generation = Volatile.Read(ref _generation);
            var value = await read(cancellationToken).ConfigureAwait(false);
            _snapshot = new Snapshot(generation, value);
            return value;
        }
        finally
        {
            _loading.Release();
        }
    }

    private sealed record Snapshot(int Generation, T Value);
}
