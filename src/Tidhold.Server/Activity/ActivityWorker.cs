using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Activity;

/// <summary>Runs the scan every <see cref="ActivityOptions.ScanInterval"/> and the digests every <see cref="ActivityOptions.DeliveryInterval"/>.</summary>
internal sealed partial class ActivityWorker(
    IServiceScopeFactory scopes, IOptions<ActivityOptions> options, TimeProvider clock, ILogger<ActivityWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(
            RepeatAsync(options.Value.ScanInterval, services => services.GetRequiredService<ActivityScanner>().ScanAsync(stoppingToken), stoppingToken),
            RepeatAsync(options.Value.DeliveryInterval, services => services.GetRequiredService<ActivityDigestSender>().DeliverAsync(stoppingToken), stoppingToken));

    private async Task RepeatAsync(TimeSpan interval, Func<IServiceProvider, Task> pass, CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                try
                {
                    await pass(scope.ServiceProvider).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is DbException or DbUpdateException)
                {
                    // A busy database must not stop the server. The links and entries wait for the next pass.
                    LogPassFailed(exception);
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A pass over the activity feed failed. The next pass tries again.")]
    private partial void LogPassFailed(Exception exception);
}
