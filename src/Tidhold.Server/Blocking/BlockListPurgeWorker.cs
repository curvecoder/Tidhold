using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Blocking;

/// <summary>
/// Deletes the block list entries whose duration has passed, automatic bans first among them (ADR 0039). They no longer
/// block anyone, and would otherwise count against the size of the list.
/// </summary>
internal sealed partial class BlockListPurgeWorker(
    IServiceScopeFactory scopes, BlockList blockList, IOptions<BlockListOptions> options, TimeProvider clock, ILogger<BlockListPurgeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PurgeInterval, clock);
        do
        {
            await PurgeAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private async Task PurgeAsync(CancellationToken stoppingToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                var now = clock.GetUtcNow();
                var deleted = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().BlockedNetworks
                    .Where(entry => entry.ExpiresAt != null && entry.ExpiresAt <= now)
                    .ExecuteDeleteAsync(stoppingToken)
                    .ConfigureAwait(false);
                if (deleted > 0)
                {
                    blockList.Invalidate();
                    LogPurged(deleted);
                }
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException)
            {
                // A busy database must not stop the server. Expired entries block nobody meanwhile, and the next pass deletes them.
                LogPassFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired block list entries.")]
    private partial void LogPurged(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "A pass over the expired block list entries failed. The next pass tries again.")]
    private partial void LogPassFailed(Exception exception);
}
