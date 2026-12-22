using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Operations;

/// <summary>Turns the health checks, the error count and a failed update into alerts (ADR 0023).</summary>
internal sealed partial class OperationsWatch(
    HealthCheckService health,
    ErrorCounter errors,
    AlertDispatcher alerts,
    IOptions<NotificationOptions> options,
    IOptions<StorageOptions> storage,
    ILogger<OperationsWatch> logger)
{
    private const string ErrorsKey = "errors";

    /// <summary>The last failed update reported by tidholdctl since this server started, shown in the diagnostics.</summary>
    public UpdateFailureReport? LastUpdateFailure { get; private set; }

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        foreach (var (name, entry) in report.Entries)
        {
            var key = "health:" + name;
            if (entry.Status == HealthStatus.Healthy)
            {
                alerts.Clear(key);
                continue;
            }

            await alerts.RaiseAsync(
                new Alert(
                    key,
                    $"Tidhold: {name} is {entry.Status}",
                    entry.Description ?? $"The check {name} reports {entry.Status}.",
                    entry.Status == HealthStatus.Unhealthy ? AlertSeverity.Critical : AlertSeverity.Warning),
                cancellationToken).ConfigureAwait(false);
        }

        await CheckErrorsAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ReportUpdateFailureAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(storage.Value.DataDirectory, UpdateFailureReport.FileName);
        if (!File.Exists(path))
        {
            return;
        }

        var report = await ReadAsync(path, cancellationToken).ConfigureAwait(false);
        Delete(path);
        if (report is null)
        {
            return;
        }

        LastUpdateFailure = report;
        await alerts.RaiseAsync(
            new Alert(
                "update-failed:" + report.FailedVersion,
                "Tidhold: an update failed",
                string.Create(CultureInfo.InvariantCulture, $"Release {report.FailedVersion} did not start, so tidholdctl returned to {report.RunningVersion} at {report.At:u}. Read the journal (journalctl -u tidhold)."),
                AlertSeverity.Critical),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task CheckErrorsAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var count = errors.Count;
        if (settings.ErrorThreshold == 0 || count < settings.ErrorThreshold)
        {
            alerts.Clear(ErrorsKey);
            return;
        }

        await alerts.RaiseAsync(
            new Alert(ErrorsKey, "Tidhold: repeated errors", $"{count} errors or more within {settings.ErrorWindow}. Read the journal (journalctl -u tidhold).", AlertSeverity.Warning),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<UpdateFailureReport?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.LinkTarget is not null || file.Length > UpdateFailureReport.MaximumBytes)
            {
                LogUnreadableReport(path, "it is a link or too large");
                return null;
            }

            var stream = file.OpenRead();
            await using (stream.ConfigureAwait(false))
            {
                var report = await JsonSerializer.DeserializeAsync<UpdateFailureReport>(stream, JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false);
                if (report is null || !UpdateFailureReport.IsVersion(report.FailedVersion) || !UpdateFailureReport.IsVersion(report.RunningVersion))
                {
                    LogUnreadableReport(path, "a version is missing or malformed");
                    return null;
                }

                return report;
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            LogUnreadableReport(path, exception.Message);
            return null;
        }
    }

    private void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogUndeletableReport(path, exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The update report {Path} cannot be read: {Reason}")]
    private partial void LogUnreadableReport(string path, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The update report {Path} cannot be deleted, so its alert comes back at each start: {Reason}")]
    private partial void LogUndeletableReport(string path, string reason);
}
