using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Security;

namespace Tidhold.Server.Blocking;

/// <summary>Counts the lockouts the requests report, one at a time, and bans an address that reaches the limit (ADR 0039).</summary>
internal sealed partial class AutoBanWorker(
    LockoutReports reports,
    IServiceScopeFactory scopes,
    ISecurityEventLog securityLog,
    IOptions<AutoBanOptions> options,
    TimeProvider clock,
    ILogger<AutoBanWorker> logger) : BackgroundService
{
    private readonly LockoutCounter _counter = new();
    private readonly AutomaticBanLimit _limit = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var notice in reports.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            var settings = options.Value;
            if (!settings.Enabled)
            {
                continue;
            }

            var lockouts = _counter.Record(notice.Partition, clock.GetUtcNow(), settings.Window, settings.TrackedAddresses);
            if (lockouts < settings.LockoutsBeforeBan)
            {
                continue;
            }

            // Forgotten whatever the outcome: a banned address starts from zero after its ban, and a spared one is not checked
            // again at every lockout.
            _counter.Forget(notice.Partition);
            await BanAsync(notice, lockouts, stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task BanAsync(LockoutNotice notice, int lockouts, CancellationToken stoppingToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                var outcome = await scope.ServiceProvider.GetRequiredService<AutomaticBan>().BanAsync(notice, lockouts, stoppingToken).ConfigureAwait(false);
                Report(outcome, notice);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException)
            {
                // A busy database must not stop the worker. The address stays locked out by the sign-in protection, and its
                // next lockouts are counted again.
                LogBanFailed(exception, notice.Partition);
            }
        }
    }

    private void Report(BanOutcome outcome, LockoutNotice notice)
    {
        if (!_limit.Reached(outcome))
        {
            return;
        }

        securityLog.Record(new SecurityEvent(
            SecurityEventKind.AutomaticBanLimitReached,
            notice.Address,
            notice.Path,
            [new("limit", options.Value.MaximumEntries.ToString(CultureInfo.InvariantCulture))]));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The automatic ban of {Partition} could not be written.")]
    private partial void LogBanFailed(Exception exception, string partition);
}
