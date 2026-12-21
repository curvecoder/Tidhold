using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Activity;

/// <summary>
/// Sends one account one digest per chosen channel with its undelivered entries, then marks them delivered (ADR 0034).
/// Entries of an account that chose no channel, or that the server cannot reach, are marked delivered without a send: a
/// digest only ever covers what happened since the account's last one, never a backlog from before it chose a channel.
/// </summary>
internal sealed partial class UserDigestDelivery(
    TidholdDbContext database,
    IEnumerable<IDigestChannel> channels,
    ActivityDigestWriter writer,
    IOptions<ActivityOptions> options,
    IOptions<NotificationOptions> notifications,
    TimeProvider clock,
    ILogger<UserDigestDelivery> logger)
{
    private readonly IDigestChannel[] _channels = [.. channels];

    public async Task DeliverAsync(Guid recipientId, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var undelivered = database.ActivityEntries.AsNoTracking().Where(entry => entry.RecipientId == recipientId && entry.DeliveredAt == null);
        var entries = await undelivered.OrderByDescending(entry => entry.Id).Take(settings.DigestMaximumEntries).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (entries.Count == 0)
        {
            return;
        }

        // Only the entries read now are marked: one recorded while the digest is on its way goes in the next one.
        var lastId = entries[0].Id;
        var user = await database.Users.AsNoTracking().FirstOrDefaultAsync(account => account.Id == recipientId, cancellationToken).ConfigureAwait(false);
        var chosen = user is null || user.IsDisabled
            ? []
            : _channels.Where(channel => channel.IsAvailable).Select(channel => (Channel: channel, Address: channel.AddressOf(user))).Where(choice => choice.Address is not null).ToList();
        if (user is null || chosen.Count == 0)
        {
            await MarkDeliveredAsync(recipientId, lastId, cancellationToken).ConfigureAwait(false);
            return;
        }

        var today = ActivityChannelStateQueries.DayOf(clock.GetUtcNow());
        var ready = new List<(IDigestChannel Channel, string Address, ActivityChannelState State)>();
        foreach (var (channel, address) in chosen)
        {
            var state = await database.TodayAsync(recipientId, channel.Name, today, cancellationToken).ConfigureAwait(false);
            if (state.DigestsSent < settings.DigestsPerDay)
            {
                ready.Add((channel, address ?? string.Empty, state));
            }
        }

        // Every chosen channel had its digests of the day: the entries wait for tomorrow.
        if (ready.Count > 0)
        {
            var total = await undelivered.CountAsync(entry => entry.Id <= lastId, cancellationToken).ConfigureAwait(false);
            var digest = writer.Write([.. entries.AsEnumerable().Reverse()], total, user.Language);
            await SendAsync(recipientId, lastId, digest, ready, cancellationToken).ConfigureAwait(false);
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task SendAsync(
        Guid recipientId, long lastId, ActivityDigest digest, List<(IDigestChannel Channel, string Address, ActivityChannelState State)> ready, CancellationToken cancellationToken)
    {
        var sent = false;
        foreach (var (channel, address, state) in ready)
        {
            if (await TrySendAsync(channel, address, digest, recipientId, cancellationToken).ConfigureAwait(false))
            {
                state.DigestsSent++;
                state.FailedAttempts = 0;
                sent = true;
            }
            else
            {
                state.FailedAttempts++;
            }
        }

        // As with the alerts: once one channel took the digest it is not sent again. If none did, the next round tries,
        // until every channel failed too many times in a row: an address that will never work must not be tried forever.
        if (sent)
        {
            await MarkDeliveredAsync(recipientId, lastId, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (ready.TrueForAll(choice => choice.State.FailedAttempts >= options.Value.MaximumDeliveryAttempts))
        {
            LogGaveUp(recipientId, string.Join(", ", ready.Select(choice => choice.Channel.Name)), ready[0].State.FailedAttempts);
            ready.ForEach(choice => choice.State.FailedAttempts = 0);
            await MarkDeliveredAsync(recipientId, lastId, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<int> MarkDeliveredAsync(Guid recipientId, long lastId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return database.ActivityEntries
            .Where(entry => entry.RecipientId == recipientId && entry.DeliveredAt == null && entry.Id <= lastId)
            .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.DeliveredAt, now), cancellationToken);
    }

    private async Task<bool> TrySendAsync(IDigestChannel channel, string address, ActivityDigest digest, Guid recipientId, CancellationToken cancellationToken)
    {
        var timeout = notifications.Value.SendTimeout;
        using var expiry = new CancellationTokenSource(timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, expiry.Token);
        try
        {
            await channel.SendAsync(address, digest, linked.Token).ConfigureAwait(false);
            return true;
        }
        catch (NotificationException exception)
        {
            LogSendFailed(channel.Name, recipientId, exception.Message);
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the send time limit ended it: this account's digest waits for the next round, the others go on.
            LogSendFailed(channel.Name, recipientId, $"No answer within {timeout}.");
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The activity digest of account {UserId} could not be sent by {Channel}: {Error}. The next round tries again.")]
    private partial void LogSendFailed(string channel, Guid userId, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "The activity digest of account {UserId} failed {Attempts} times in a row by {Channels}. Its entries are given up.")]
    private partial void LogGaveUp(Guid userId, string channels, int attempts);
}
