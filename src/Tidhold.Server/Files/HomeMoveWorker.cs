using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Tidhold.Server.Files;

/// <summary>
/// Runs the queued moves of homes one at a time, in the order they were asked for (ADR 0013). Moves are only queued by this
/// process, so the worker sleeps until one is asked for instead of reading the database on a timer.
/// </summary>
internal sealed partial class HomeMoveWorker(IServiceScopeFactory scopes, HomeMoveQueue queue, ILogger<HomeMoveWorker> logger) : BackgroundService
{
    // Recovery runs before the server answers, so no request sees a move left half-way by the previous run.
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await scope.ServiceProvider.GetRequiredService<HomeMoveExecutor>().RecoverAsync(cancellationToken).ConfigureAwait(false);
        }

        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!await RunNextAsync(stoppingToken).ConfigureAwait(false))
            {
                await queue.WaitAsync(stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<bool> RunNextAsync(CancellationToken stoppingToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var executor = scope.ServiceProvider.GetRequiredService<HomeMoveExecutor>();
            try
            {
                if (await executor.FindNextAsync(stoppingToken).ConfigureAwait(false) is not { } moveId)
                {
                    return false;
                }

                await executor.RunAsync(moveId, stoppingToken).ConfigureAwait(false);
                return true;
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException)
            {
                // A database error must not stop the whole server. The move stays in its state and is tried again when the next
                // move is asked for or, if it was copying, restarted at the next start.
                LogDatabaseError(exception);
                return false;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The home move worker could not read or save a move.")]
    private partial void LogDatabaseError(Exception exception);
}
