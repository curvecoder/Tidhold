using Microsoft.Extensions.Options;

namespace Tidhold.Server.Operations;

/// <summary>Reports a failed update at start, then runs the checks every <see cref="NotificationOptions.CheckInterval"/>.</summary>
internal sealed class OperationsMonitor(OperationsWatch watch, IOptions<NotificationOptions> options, TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await watch.ReportUpdateFailureAsync(stoppingToken).ConfigureAwait(false);
        using var timer = new PeriodicTimer(options.Value.CheckInterval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await watch.CheckAsync(stoppingToken).ConfigureAwait(false);
        }
    }
}
