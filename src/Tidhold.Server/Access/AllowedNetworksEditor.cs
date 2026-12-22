using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Access;

/// <summary>
/// Reads and replaces the allowed networks lists of the database. Each change is written to the security log and told to the
/// other administrators, as a sensitive setting is (ADR 0037, ADR 0039).
/// </summary>
internal sealed class AllowedNetworksEditor(
    TidholdDbContext database,
    AllowedNetworkLists lists,
    ISecurityEventLog securityLog,
    ActivityRecorder activity,
    TimeProvider clock,
    IHostApplicationLifetime lifetime)
{
    /// <summary>The networks of a list, in the order they were given.</summary>
    public async Task<IReadOnlyList<string>> StoredAsync(AllowedNetworkList list, CancellationToken cancellationToken) =>
        await database.AllowedNetworks.AsNoTracking()
            .Where(row => row.List == list)
            .OrderBy(row => row.Id)
            .Select(row => row.Network)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Replaces a list with <paramref name="networks"/>, already validated and normalized.</summary>
    public async Task ReplaceAsync(AllowedNetworkList list, IReadOnlyList<string> networks, AllowedNetworksAuthor author, CancellationToken cancellationToken)
    {
        // One write transaction, which Entity Framework opens with BEGIN IMMEDIATE: two changes at the same moment run one after
        // the other, so the list never ends as a mix of both and each log line tells what the list held before it.
        IReadOnlyList<string> before;
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            before = await StoredAsync(list, cancellationToken).ConfigureAwait(false);
            await database.AllowedNetworks.Where(row => row.List == list).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            database.AllowedNetworks.AddRange(networks.Select(network => new AllowedNetwork { List = list, Network = network, CreatedAt = now }));
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        lists.Invalidate();
        var name = AllowedNetworkListName.Of(list);
        securityLog.Record(new SecurityEvent(
            SecurityEventKind.AllowedNetworksChanged,
            author.ClientAddress,
            author.Path,
            [new("by", author.By), new("list", name), new("old", string.Join(',', before)), new("new", string.Join(',', networks))]));

        // The list is already stored when this runs. Following the client's token would let whoever made the change drop the
        // connection and keep the other administrators from hearing of it, so only the server shutting down stops it.
        await activity.RecordAllowedNetworksChangedAsync(author.ActorId, name, lifetime.ApplicationStopping).ConfigureAwait(false);
    }
}
