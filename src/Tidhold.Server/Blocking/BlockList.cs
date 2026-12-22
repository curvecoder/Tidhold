using System.Net;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Blocking;

/// <summary>
/// The blocked networks, read from the database once and kept in memory, since every request is checked against them.
/// A change through administration, or an automatic ban, makes the next request read them again.
/// </summary>
internal sealed class BlockList(IServiceScopeFactory scopes, TimeProvider timeProvider) : IDisposable
{
    private readonly DatabaseSnapshot<IReadOnlyList<Entry>> _entries = new(cancellationToken => ReadAsync(scopes, timeProvider, cancellationToken));

    public async ValueTask<bool> IsBlockedAsync(IPAddress? address, CancellationToken cancellationToken)
    {
        if (address is null)
        {
            return false;
        }

        var entries = await _entries.GetAsync(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        var normalized = BlockedRange.Normalize(address);
        return entries.Any(entry => (entry.ExpiresAt is null || entry.ExpiresAt > now) && entry.Network.Contains(normalized));
    }

    /// <summary>Called after the database changed. Called after the commit, so a later read sees the change.</summary>
    public void Invalidate() => _entries.Invalidate();

    public void Dispose() => _entries.Dispose();

    private static async Task<IReadOnlyList<Entry>> ReadAsync(IServiceScopeFactory scopes, TimeProvider timeProvider, CancellationToken cancellationToken)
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

            // Rows are validated when added. One that no longer parses is skipped rather than blocking nobody or everybody.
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
}
