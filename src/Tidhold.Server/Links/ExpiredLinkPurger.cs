using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Links;

/// <summary>
/// Deletes the public links expired for longer than the retention (ADR 0047). Only the link rows go: a share link holds no
/// file of its own, and the files a drop link received belong to its owner's folder.
/// </summary>
internal sealed partial class ExpiredLinkPurger(TidholdDbContext database, IOptions<PublicLinksOptions> options, TimeProvider clock, ILogger<ExpiredLinkPurger> logger)
{
    /// <summary>Deletes the links expired for longer than the retention, a batch at a time.</summary>
    public async Task PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var before = clock.GetUtcNow() - settings.ExpiredLinkRetention;
        var deleted = 0;
        while (true)
        {
            // Short statements let a link being made or extended pass between two batches instead of waiting for the whole backlog.
            var batch = await database.PublicLinks
                .Where(link => link.ExpiresAt < before)
                .OrderBy(link => link.Id)
                .Select(link => link.Id)
                .Take(settings.ExpiredLinkCleanupBatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            // The expiry is checked again: the owner may have extended a link since the batch was read.
            deleted += await database.PublicLinks
                .Where(link => batch.Contains(link.Id) && link.ExpiresAt < before)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count < settings.ExpiredLinkCleanupBatchSize)
            {
                break;
            }
        }

        if (deleted > 0)
        {
            LogPurged(deleted, settings.ExpiredLinkRetention);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} public links expired for longer than {Retention}.")]
    private partial void LogPurged(int count, TimeSpan retention);
}

/// <summary>Deletes the public links expired for longer than the retention at the configured interval.</summary>
internal sealed partial class ExpiredLinkCleanupWorker(
    IServiceScopeFactory scopes, IOptions<PublicLinksOptions> options, TimeProvider clock, ILogger<ExpiredLinkCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.ExpiredLinkCleanupInterval, clock);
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
                await scope.ServiceProvider.GetRequiredService<ExpiredLinkPurger>().PurgeExpiredAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException)
            {
                // A busy database must not stop the server. The links wait for the next pass, still expired and refused to visitors.
                LogPassFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A pass over the expired public links failed. The next pass tries again.")]
    private partial void LogPassFailed(Exception exception);
}
