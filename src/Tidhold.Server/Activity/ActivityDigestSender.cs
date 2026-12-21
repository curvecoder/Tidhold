using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Activity;

/// <summary>
/// One round of digests: the accounts with undelivered entries, those waiting longest first, each served in its own scope by
/// <see cref="UserDigestDelivery"/> a few at a time (ADR 0034). A slow or failing channel of one account holds up only the
/// account it serves, for at most the send time limit.
/// </summary>
internal sealed partial class ActivityDigestSender(
    TidholdDbContext database, IServiceScopeFactory scopes, IOptions<ActivityOptions> options, ILogger<ActivityDigestSender> logger)
{
    public async Task DeliverAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var recipients = await database.ActivityEntries.AsNoTracking()
            .Where(entry => entry.DeliveredAt == null)
            .GroupBy(entry => entry.RecipientId)
            .Select(group => new { RecipientId = group.Key, Oldest = group.Min(entry => entry.Id) })
            .OrderBy(recipient => recipient.Oldest)
            .Take(settings.UsersPerRound)
            .Select(recipient => recipient.RecipientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = settings.DeliveryParallelism, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(recipients, parallel, DeliverToAsync).ConfigureAwait(false);
    }

    private async ValueTask DeliverToAsync(Guid recipientId, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                await scope.ServiceProvider.GetRequiredService<UserDigestDelivery>().DeliverAsync(recipientId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException)
            {
                // A busy database fails this account's digest only. Its entries stay undelivered for the next round.
                LogAccountFailed(exception, recipientId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The activity digest of account {UserId} could not be prepared. The next round tries again.")]
    private partial void LogAccountFailed(Exception exception, Guid userId);
}
