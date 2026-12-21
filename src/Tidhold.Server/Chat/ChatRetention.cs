using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Chat;

/// <summary>
/// Deletes the messages older than the retention an administrator set (ADR 0036). Conversations stay, even once empty: their
/// members still hold them, and the next message fills them again.
/// </summary>
internal sealed partial class ChatRetention(TidholdDbContext database, IOptions<ChatOptions> options, TimeProvider clock, ILogger<ChatRetention> logger)
{
    /// <summary>Deletes the expired messages a batch at a time. A retention of 0 keeps every message.</summary>
    public async Task PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.RetentionDays == 0)
        {
            return;
        }

        var expiry = clock.GetUtcNow().AddDays(-settings.RetentionDays);
        var deleted = 0;
        while (true)
        {
            // Short statements let a message being sent pass between two batches instead of waiting for the whole backlog.
            var batch = await database.ChatMessages
                .Where(message => message.SentAt < expiry)
                .OrderBy(message => message.Id)
                .Select(message => message.Id)
                .Take(settings.RetentionBatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            deleted += await database.ChatMessages.Where(message => batch.Contains(message.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            if (batch.Count < settings.RetentionBatchSize)
            {
                break;
            }
        }

        if (deleted > 0)
        {
            LogPurged(deleted, settings.RetentionDays);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} chat messages older than {Days} days.")]
    private partial void LogPurged(int count, int days);
}

/// <summary>Deletes the expired chat messages at the configured interval.</summary>
internal sealed partial class ChatRetentionWorker(
    IServiceScopeFactory scopes, IOptions<ChatOptions> options, TimeProvider clock, ILogger<ChatRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.RetentionInterval, clock);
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
                await scope.ServiceProvider.GetRequiredService<ChatRetention>().PurgeExpiredAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException)
            {
                // A busy database must not stop the server. The messages wait for the next pass.
                LogPassFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A pass over the expired chat messages failed. The next pass tries again.")]
    private partial void LogPassFailed(Exception exception);
}
