using AwesomeAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Operations;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

public sealed class OperationsWatchTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("tidhold-watch-").FullName;
    private readonly RecordingNotificationChannel _channel = new("ntfy");
    private readonly FakeTimeProvider _clock = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_data, recursive: true);

    [Fact]
    public async Task CheckAsync_WhenACheckIsDegraded_RaisesAnAlertWithItsDescription()
    {
        var watch = Watch(new ScriptedHealth(("free-space", HealthStatus.Degraded, "120 MB left on the data disk.")));

        await watch.CheckAsync(Token);

        _channel.Sent.Should().ContainSingle().Which.Message.Should().Contain("120 MB left on the data disk.");
    }

    [Theory]
    [InlineData(nameof(HealthStatus.Degraded), nameof(AlertSeverity.Warning))]
    [InlineData(nameof(HealthStatus.Unhealthy), nameof(AlertSeverity.Critical))]
    public async Task CheckAsync_WhenACheckIsNotHealthy_RaisesAnAlertWhoseSeverityFollowsTheStatus(string status, string severity)
    {
        var watch = Watch(new ScriptedHealth(("database", Enum.Parse<HealthStatus>(status), "The database cannot be opened.")));

        await watch.CheckAsync(Token);

        _channel.Sent.Should().ContainSingle().Which.Severity.Should().Be(Enum.Parse<AlertSeverity>(severity));
    }

    [Fact]
    public async Task CheckAsync_WhenEveryCheckIsHealthy_RaisesNothing()
    {
        var watch = Watch(new ScriptedHealth(("free-space", HealthStatus.Healthy, null)));

        await watch.CheckAsync(Token);

        _channel.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task CheckAsync_WhenErrorsReachTheThreshold_RaisesAnAlert()
    {
        var counter = new ErrorCounter(_clock, Options.Create(new NotificationOptions()));
        var watch = Watch(new ScriptedHealth(), counter, errorThreshold: 3);
        using var provider = new ErrorCountingLoggerProvider(counter);
        var logger = provider.CreateLogger("Tidhold.Server.Files.FileEndpoints");
        for (var i = 0; i < 3; i++)
        {
            logger.LogError("failed");
        }

        await watch.CheckAsync(Token);

        var alert = _channel.Sent.Should().ContainSingle().Which;
        alert.Key.Should().Be("errors");
        alert.Severity.Should().Be(AlertSeverity.Warning);
    }

    [Fact]
    public async Task ReportUpdateFailureAsync_WhenTidholdctlLeftAReport_RaisesAnAlertAndRemovesTheFile()
    {
        var report = Path.Combine(_data, UpdateFailureReport.FileName);
        await File.WriteAllTextAsync(report, """{"failedVersion":"0.5.0","runningVersion":"0.4.0","at":"2026-12-21T10:00:00Z"}""", Token);
        var watch = Watch(new ScriptedHealth());

        await watch.ReportUpdateFailureAsync(Token);

        var alert = _channel.Sent.Should().ContainSingle().Which;
        alert.Message.Should().Contain("0.5.0").And.Contain("0.4.0");
        alert.Severity.Should().Be(AlertSeverity.Critical);
        File.Exists(report).Should().BeFalse();
        watch.LastUpdateFailure.Should().NotBeNull();
    }

    [Theory]
    [InlineData("""{"failedVersion":"0.5.0\nforged line","runningVersion":"0.4.0","at":"2026-12-21T10:00:00Z"}""")]
    [InlineData("""{"runningVersion":"0.4.0"}""")]
    [InlineData("not json")]
    public async Task ReportUpdateFailureAsync_WhenTheReportIsNotValid_RemovesItWithoutAnAlert(string content)
    {
        var report = Path.Combine(_data, UpdateFailureReport.FileName);
        await File.WriteAllTextAsync(report, content, Token);
        var watch = Watch(new ScriptedHealth());

        await watch.ReportUpdateFailureAsync(Token);

        _channel.Sent.Should().BeEmpty();
        File.Exists(report).Should().BeFalse();
        watch.LastUpdateFailure.Should().BeNull();
    }

    private OperationsWatch Watch(HealthCheckService health, ErrorCounter? counter = null, int errorThreshold = 20)
    {
        var settings = Options.Create(new NotificationOptions { ErrorThreshold = errorThreshold });
        var alerts = new AlertDispatcher([_channel], settings, Localization.ServerTexts.Load(Path.Combine(AppContext.BaseDirectory, Localization.ServerTexts.FolderName)), _clock, NullLogger<AlertDispatcher>.Instance);
        return new OperationsWatch(
            health,
            counter ?? new ErrorCounter(_clock, settings),
            alerts,
            settings,
            Options.Create(new StorageOptions { DataDirectory = _data }),
            NullLogger<OperationsWatch>.Instance);
    }

    private sealed class ScriptedHealth(params (string Name, HealthStatus Status, string? Description)[] entries) : HealthCheckService
    {
        public override Task<HealthReport> CheckHealthAsync(Func<HealthCheckRegistration, bool>? predicate, CancellationToken cancellationToken = default) =>
            Task.FromResult(new HealthReport(
                entries.ToDictionary(entry => entry.Name, entry => new HealthReportEntry(entry.Status, entry.Description, TimeSpan.Zero, exception: null, data: null), StringComparer.Ordinal),
                TimeSpan.Zero));
    }
}
