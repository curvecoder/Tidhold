using System.Net;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Blocking;

/// <summary>
/// The blocked networks, read from the database once and kept in memory, since every request is checked against them.
/// A change through administration makes the next request read them again.
/// </summary>
internal sealed class BlockList(IServiceScopeFactory scopes, TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile Snapshot? _snapshot;
    private int _generation;

    public async ValueTask<bool> IsBlockedAsync(IPAddress? address, CancellationToken cancellationToken)
    {
        if (address is null)
        {
            return false;
        }

        var entries = Current() ?? await LoadAsync(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        var normalized = BlockedRange.Normalize(address);
        return entries.Any(entry => (entry.ExpiresAt is null || entry.ExpiresAt > now) && entry.Network.Contains(normalized));
    }

    /// <summary>Called after the database changed; called after the commit, so a later read sees the change.</summary>
    public void Invalidate() => Interlocked.Increment(ref _generation);

    public void Dispose() => _loading.Dispose();

    // A snapshot is used only while no change happened since its generation was read, which was before its query. A load
    // that overlaps a change therefore never hides the change: its snapshot is outdated as soon as it is stored.
    private IReadOnlyList<Entry>? Current() =>
        _snapshot is { } snapshot && snapshot.Generation == Volatile.Read(ref _generation) ? snapshot.Entries : null;

    private async Task<IReadOnlyList<Entry>> LoadAsync(CancellationToken cancellationToken)
    {
        await _loading.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Current() is { } loaded)
            {
                return loaded;
            }

            var generation = Volatile.Read(ref _generation);
            var entries = await ReadAsync(cancellationToken).ConfigureAwait(false);
            _snapshot = new Snapshot(generation, entries);
            return entries;
        }
        finally
        {
            _loading.Release();
        }
    }

    private async Task<List<Entry>> ReadAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var now = timeProvider.GetUtcNow();
            var rows = await database.BlockedNetworks.AsNoTracking()
                .Where(row => row.ExpiresAt == null || row.ExpiresAt > now)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            // Rows are validated when added; one that no longer parses is skipped rather than blocking nobody or everybody.
            List<Entry> entries = [];
            foreach (var row in rows)
            {
                if (BlockedRange.Parse(row.Network) is { } network)
                {
                    entries.Add(new Entry(network, row.ExpiresAt));
                }
            }

            return entries;
        }
    }

    private sealed record Entry(IPNetwork Network, DateTimeOffset? ExpiresAt);

    private sealed record Snapshot(int Generation, IReadOnlyList<Entry> Entries);
}
