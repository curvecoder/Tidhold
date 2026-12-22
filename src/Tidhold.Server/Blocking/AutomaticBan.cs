using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Access;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Blocking;

/// <summary>What became of an automatic ban.</summary>
internal enum BanOutcome
{
    /// <summary>The ban was written.</summary>
    Banned,

    /// <summary>The network must never be banned, is banned already, or the block list is full.</summary>
    NotWritten,

    /// <summary>The automatic bans reached Tidhold:AutoBan:MaximumEntries.</summary>
    QuotaReached,
}

/// <summary>
/// Puts an address locked out again and again on the block list for a while (ADR 0039). Behind a proxy, fail2ban on the
/// Tidhold host sees only the proxy's address at the network level and cannot block anyone, so Tidhold bans by itself.
/// </summary>
internal sealed partial class AutomaticBan(
    TidholdDbContext database,
    BlockList blockList,
    AllowedNetworkLists allowedNetworks,
    ProtectedNetworks protectedNetworks,
    ISecurityEventLog securityLog,
    ActivityRecorder activity,
    IOptions<AutoBanOptions> options,
    IOptions<BlockListOptions> blockListOptions,
    TimeProvider clock,
    ILogger<AutomaticBan> logger)
{
    /// <summary>Bans the address or IPv6 network of <paramref name="notice"/>, unless it must never be banned.</summary>
    /// <returns>What became of the ban.</returns>
    public async Task<BanOutcome> BanAsync(LockoutNotice notice, int lockouts, CancellationToken cancellationToken)
    {
        if (BlockedRange.Parse(notice.Partition) is not { } network)
        {
            return BanOutcome.NotWritten;
        }

        if (await SparedAsync(network, cancellationToken).ConfigureAwait(false) is { } reason)
        {
            LogSpared(network.ToString(), reason);
            return BanOutcome.NotWritten;
        }

        var settings = options.Value;
        var now = clock.GetUtcNow();
        var entry = new BlockedNetwork
        {
            Id = Guid.NewGuid(),
            Network = network.ToString(),
            CreatedAt = now,
            ExpiresAt = now + settings.Duration,
            IsAutomatic = true,
            Lockouts = lockouts,
            LockoutWindow = settings.Window,
        };
        var outcome = await AddAsync(entry, cancellationToken).ConfigureAwait(false);
        if (outcome != BanOutcome.Banned)
        {
            return outcome;
        }

        blockList.Invalidate();
        securityLog.Record(new SecurityEvent(
            SecurityEventKind.AddressBanned,
            notice.Address,
            notice.Path,
            [
                new("network", entry.Network),
                new("lockouts", lockouts.ToString(CultureInfo.InvariantCulture)),
                new("until", entry.ExpiresAt.Value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
            ]));
        return BanOutcome.Banned;
    }

    // The loopback and the proxies carry every client's requests. The allowed networks are where the administrators are:
    // banning one of them after a few mistyped passwords would lock them out of the screen that lifts the ban.
    private async Task<string?> SparedAsync(IPNetwork network, CancellationToken cancellationToken)
    {
        if (protectedNetworks.ProtectedPartOf(network) is { } protectedPart)
        {
            return protectedPart;
        }

        if ((await allowedNetworks.AdministrationAsync(cancellationToken).ConfigureAwait(false)).Overlaps(network))
        {
            return "the administration networks";
        }

        return (await allowedNetworks.SignedInAreaAsync(cancellationToken).ConfigureAwait(false)).Overlaps(network) ? "the signed-in area networks" : null;
    }

    /// <summary>
    /// Adds the entry and tells the administrators, unless the network is already blocked or the list is full, in one write
    /// transaction: a ban never stands without its activity entry.
    /// </summary>
    private async Task<BanOutcome> AddAsync(BlockedNetwork entry, CancellationToken cancellationToken)
    {
        // Entity Framework opens the transaction with BEGIN IMMEDIATE: an administrator adding an entry at the same moment waits,
        // so the two never pass the limit together, and the check for an existing entry sees every committed one.
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var now = entry.CreatedAt;
            if (await database.BlockedNetworks.AnyAsync(row => row.Network == entry.Network && (row.ExpiresAt == null || row.ExpiresAt > now), cancellationToken).ConfigureAwait(false))
            {
                return BanOutcome.NotWritten;
            }

            await database.BlockedNetworks.Where(row => row.ExpiresAt != null && row.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            if (await database.BlockedNetworks.CountAsync(row => row.IsAutomatic, cancellationToken).ConfigureAwait(false) >= options.Value.MaximumEntries)
            {
                return BanOutcome.QuotaReached;
            }

            if (await database.BlockedNetworks.CountAsync(cancellationToken).ConfigureAwait(false) >= blockListOptions.Value.MaximumEntries)
            {
                LogListFull(entry.Network);
                return BanOutcome.NotWritten;
            }

            database.BlockedNetworks.Add(entry);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await activity.RecordAddressBannedAsync(entry.Network, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return BanOutcome.Banned;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Network} was locked out repeatedly but is not banned: it contains {Reason}.")]
    private partial void LogSpared(string network, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Network} was not banned: the block list is full. Remove entries or raise Tidhold:BlockList:MaximumEntries.")]
    private partial void LogListFull(string network);
}
