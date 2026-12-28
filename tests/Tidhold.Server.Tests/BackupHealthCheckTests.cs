using AwesomeAssertions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Health;
using Tidhold.Server.Operations;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

/// <summary>The backup check reads the status tidholdctl backup leaves beside the database (ADR 0050).</summary>
public sealed class BackupHealthCheckTests : IDisposable
{
    private readonly DirectoryInfo _data = Directory.CreateTempSubdirectory("tidhold-backup-status-");
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Delete(recursive: true);

    [Fact]
    public async Task Check_WhenNoBackupHasRun_IsHealthy()
    {
        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Healthy);
        result.Description.Should().Be("No backup has run yet.");
    }

    [Fact]
    public async Task Check_WhenTheLastBackupSucceededRecently_IsHealthy()
    {
        await WriteStatusAsync("""{"finishedAt":"2026-12-23T03:41:00Z","result":"succeeded","copy":"20261223-033000","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-12-23T03:41:00Z"}""");

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Healthy);
    }

    [Theory]
    [InlineData("succeeded")]
    [InlineData("failed")]
    public async Task Check_WhenScheduledBackupsWereTurnedOff_IsHealthyHoweverOldTheLastOneIs(string result)
    {
        await WriteStatusAsync($$"""{"finishedAt":"2026-11-01T03:41:00Z","result":"{{result}}","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-11-01T03:41:00Z","scheduleOffAt":"2026-11-02T00:00:00Z"}""");

        var check = await CheckAsync();

        check.Status.Should().Be(HealthStatus.Healthy);
        check.Description.Should().Be("Scheduled backups are off.");
    }

    [Theory]
    [InlineData("succeeded", HealthStatus.Healthy)]
    [InlineData("failed", HealthStatus.Degraded)]
    public async Task Check_WhenACopyWasMadeAfterTheScheduleWasTurnedOff_StillTellsOfAFailure(string result, HealthStatus expected)
    {
        await WriteStatusAsync($$"""{"finishedAt":"2026-12-01T03:41:00Z","result":"{{result}}","destination":"/mnt/backup/tidhold","sizeBytes":0,"copiedBytes":0,"problems":1,"scheduleOffAt":"2026-11-02T00:00:00Z"}""");

        (await CheckAsync()).Status.Should().Be(expected);
    }

    [Fact]
    public async Task Check_WhenTheLastBackupFailed_IsDegradedWithoutNamingAnyPath()
    {
        await WriteStatusAsync("""{"finishedAt":"2026-12-23T03:30:02Z","result":"failed","destination":"/mnt/backup/tidhold","sizeBytes":0,"copiedBytes":0,"lastSuccessAt":"2026-12-22T03:41:00Z","problem":"The destination /mnt/backup/tidhold does not exist. Is its disk mounted?","problems":1}""");

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("The last backup failed. Problems found: 1. The administration diagnostics list them.");
    }

    [Fact]
    public async Task Check_WhenTheCheckOfTheLastCopyFailed_IsDegradedWithTheCountOfProblemsOnly()
    {
        await WriteStatusAsync("""{"finishedAt":"2026-12-23T03:41:00Z","result":"check-failed","copy":"20261223-033000","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-12-22T03:41:00Z","problem":"/mnt/backup/tidhold/20261223-033000/files/ana/medical-report.pdf differs from its source /data/ana/medical-report.pdf.","problems":3}""");

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("The check of the last backup failed. Problems found: 3. Run tidholdctl backup --list to read them.");
    }

    [Fact]
    public async Task Check_WhenTheLastSuccessIsOlderThanTheMaximumAge_IsDegraded()
    {
        await WriteStatusAsync("""{"finishedAt":"2026-12-20T03:41:00Z","result":"succeeded","copy":"20261220-033000","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-12-20T03:41:00Z"}""");

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("The last backup that succeeded is from 2026-12-20 03:41:00Z.");
    }

    [Fact]
    public async Task Check_WhenTheMaximumAgeIsZero_LeavesAnOldBackupAlone()
    {
        await WriteStatusAsync("""{"finishedAt":"2026-12-01T03:41:00Z","result":"succeeded","copy":"20261201-033000","destination":"/mnt/backup/tidhold","sizeBytes":2048,"copiedBytes":10,"lastSuccessAt":"2026-12-01T03:41:00Z"}""");

        var result = await CheckAsync(maximumAge: TimeSpan.Zero);

        result.Status.Should().Be(HealthStatus.Healthy);
    }

    [Theory]
    [InlineData("""{"finishedAt":"2026-12-23T03:41:00Z","result":"deleted everything"}""")]
    [InlineData("not json")]
    public async Task Check_WhenTheStatusCannotBeRead_IsDegraded(string content)
    {
        await WriteStatusAsync(content);

        var result = await CheckAsync();

        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("The status of the last backup cannot be read.");
    }

    private Task WriteStatusAsync(string content) => File.WriteAllTextAsync(Path.Combine(_data.FullName, BackupStatusReport.FileName), content, Token);

    private Task<HealthCheckResult> CheckAsync(TimeSpan? maximumAge = null)
    {
        var reader = new BackupStatusReader(Options.Create(new StorageOptions { DataDirectory = _data.FullName }), NullLogger<BackupStatusReader>.Instance);
        var notifications = Options.Create(new NotificationOptions { BackupMaximumAge = maximumAge ?? TimeSpan.FromDays(2) });
        return new BackupHealthCheck(reader, notifications, _clock).CheckHealthAsync(new HealthCheckContext(), Token);
    }
}
