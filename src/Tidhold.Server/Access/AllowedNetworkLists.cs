using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Administration;
using Tidhold.Server.Blocking;
using Tidhold.Server.Data;

namespace Tidhold.Server.Access;

/// <summary>
/// The allowed networks in force (ADR 0039). The lists of the database are read once and kept in memory, since every request
/// is checked against them. For administration, a list named in the settings file wins over the database.
/// </summary>
internal sealed partial class AllowedNetworkLists(IServiceScopeFactory scopes, AdministrationNetworks settingsFile, ILogger<AllowedNetworkLists> logger) : IDisposable
{
    private readonly DatabaseSnapshot<IReadOnlyDictionary<AllowedNetworkList, NetworkAllowList>> _stored = new(cancellationToken => ReadAsync(scopes, logger, cancellationToken));

    /// <summary>Whether <c>Tidhold:Administration:AllowedNetworks</c> names networks, which then cannot be changed here.</summary>
    public bool AdministrationFromSettingsFile => settingsFile.List.IsRestricted;

    /// <summary>The networks administration answers from: those of the settings file, or else those of the database.</summary>
    public async ValueTask<NetworkAllowList> AdministrationAsync(CancellationToken cancellationToken) =>
        AdministrationFromSettingsFile ? settingsFile.List : await StoredAsync(AllowedNetworkList.Administration, cancellationToken).ConfigureAwait(false);

    /// <summary>The networks sign-in and the signed-in area answer from.</summary>
    public ValueTask<NetworkAllowList> SignedInAreaAsync(CancellationToken cancellationToken) => StoredAsync(AllowedNetworkList.SignedInArea, cancellationToken);

    /// <summary>Called after the database changed. Called after the commit, so a later read sees the change.</summary>
    public void Invalidate() => _stored.Invalidate();

    public void Dispose() => _stored.Dispose();

    private async ValueTask<NetworkAllowList> StoredAsync(AllowedNetworkList list, CancellationToken cancellationToken) =>
        (await _stored.GetAsync(cancellationToken).ConfigureAwait(false)).GetValueOrDefault(list, NetworkAllowList.Everyone);

    private static async Task<IReadOnlyDictionary<AllowedNetworkList, NetworkAllowList>> ReadAsync(
        IServiceScopeFactory scopes, ILogger<AllowedNetworkLists> logger, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var rows = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().AllowedNetworks.AsNoTracking()
                .Select(row => new { row.List, row.Network })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            return rows.GroupBy(row => row.List).ToDictionary(group => group.Key, group => Read(group.Key, [.. group.Select(row => row.Network)], logger));
        }
    }

    // Rows are validated when stored, so an unreadable one was changed in the database by hand. The list fails closed: it
    // keeps the networks it can read, and a list left with none lets nobody in, rather than everyone as an empty list does.
    // tidholdctl allowed-networks clear empties it.
    private static NetworkAllowList Read(AllowedNetworkList list, IReadOnlyList<string> rows, ILogger<AllowedNetworkLists> logger)
    {
        List<System.Net.IPNetwork> networks = [];
        var unreadable = false;
        foreach (var row in rows)
        {
            if (BlockedRange.Parse(row) is { } network)
            {
                networks.Add(network);
                continue;
            }

            unreadable = true;
            LogUnreadableRow(logger, row, AllowedNetworkListName.Of(list));
        }

        return new NetworkAllowList(networks, unreadable);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The allowed network '{Network}' of the list {List} cannot be read. The list stays closed to every other network.")]
    private static partial void LogUnreadableRow(ILogger logger, string network, string list);
}
