using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Health;

/// <summary>
/// Reports Degraded when the last backup failed, when its check failed, or when no backup has succeeded for longer than
/// <see cref="NotificationOptions.BackupMaximumAge"/>, so that the alert channels tell the administrator (ADR 0050). It is
/// not part of readiness: a backup disk that was unplugged must not make an update roll back.
/// </summary>
/// <remarks>
/// Its description becomes the text of the alerts and of the status endpoint, which a status:read token reads, so it gives
/// the number of problems and never their text: that names the files of the family. The diagnostics show it to administrators.
/// </remarks>
internal sealed class BackupHealthCheck(BackupStatusReader reader, IOptions<NotificationOptions> options, TimeProvider clock) : IHealthCheck
{
    private const string ScheduleOff = "Scheduled backups are off.";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var reading = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Unreadable)
        {
            return HealthCheckResult.Degraded("The status of the last backup cannot be read.");
        }

        if (reading.Report is not { } status)
        {
            return HealthCheckResult.Healthy("No backup has run yet.");
        }

        // The administrator chose it, often because the whole machine is saved another way. A copy made since then, by hand or
        // by a task of their own, still tells when it fails.
        if (status.ScheduleOffAt >= status.FinishedAt)
        {
            return HealthCheckResult.Healthy(ScheduleOff);
        }

        if (string.Equals(status.Result, BackupStatusReport.Failed, StringComparison.Ordinal))
        {
            return HealthCheckResult.Degraded(string.Create(CultureInfo.InvariantCulture, $"The last backup failed. Problems found: {Math.Max(status.Problems, 1)}. The administration diagnostics list them."));
        }

        if (string.Equals(status.Result, BackupStatusReport.CheckFailed, StringComparison.Ordinal))
        {
            return HealthCheckResult.Degraded(string.Create(CultureInfo.InvariantCulture, $"The check of the last backup failed. Problems found: {Math.Max(status.Problems, 1)}. Run tidholdctl backup --list to read them."));
        }

        if (status.ScheduleOffAt is not null)
        {
            return HealthCheckResult.Healthy(ScheduleOff);
        }

        var maximumAge = options.Value.BackupMaximumAge;
        var lastSuccessAt = status.LastSuccessAt ?? status.FinishedAt;
        if (maximumAge > TimeSpan.Zero && clock.GetUtcNow() - lastSuccessAt > maximumAge)
        {
            return HealthCheckResult.Degraded(string.Create(CultureInfo.InvariantCulture, $"The last backup that succeeded is from {lastSuccessAt:u}."));
        }

        return HealthCheckResult.Healthy(string.Create(CultureInfo.InvariantCulture, $"The last backup succeeded at {status.FinishedAt:u}."));
    }
}
