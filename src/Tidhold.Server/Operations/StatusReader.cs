using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Health;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Operations;

/// <summary>
/// The status of the server for monitoring, such as a Home Assistant sensor (ADR 0041): version, uptime, health checks,
/// disks, accounts and the alerts not yet ended. Unlike the diagnostics, it names no folder and no address.
/// </summary>
internal sealed class StatusReader(
    HealthCheckService health,
    AlertDispatcher alerts,
    TidholdDbContext database,
    IFreeSpaceReader disks,
    IOptions<StorageOptions> storage,
    IOptions<HealthSettings> healthSettings,
    BackupStatusReader backups,
    TimeProvider clock)
{
    public async Task<ServerStatus> ReadAsync(CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        var startedAt = DiagnosticsReader.StartedAt();
        var locations = await database.StorageLocations.AsNoTracking().OrderBy(location => location.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        var accounts = await database.Users.AsNoTracking()
            .GroupBy(user => new { user.IsServiceAccount, user.IsDisabled })
            .Select(group => new { group.Key.IsServiceAccount, group.Key.IsDisabled, Count = group.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var people = accounts.Where(group => !group.IsServiceAccount).ToList();

        var backup = (await backups.ReadAsync(cancellationToken).ConfigureAwait(false)).Report;
        var locationStatuses = new List<DiskStatus>(locations.Count);
        foreach (var location in locations)
        {
            locationStatuses.Add(await MeasureAsync(location.Name, location.RootPath, () => StorageLocationCatalog.IsAvailable(location), cancellationToken).ConfigureAwait(false));
        }

        return new ServerStatus(
            DiagnosticsReader.Version,
            report.Status.ToString(),
            startedAt,
            (long)(clock.GetUtcNow() - startedAt).TotalSeconds,
            [.. report.Entries.Select(entry => new CheckView(entry.Key, entry.Value.Status.ToString(), entry.Value.Description)).OrderBy(check => check.Name, StringComparer.Ordinal)],
            await MeasureAsync("data", storage.Value.DataDirectory, () => Directory.Exists(storage.Value.DataDirectory), cancellationToken).ConfigureAwait(false),
            locationStatuses,
            new AccountCounts(people.Sum(group => group.Count), people.Where(group => !group.IsDisabled).Sum(group => group.Count), accounts.Where(group => group.IsServiceAccount).Sum(group => group.Count)),
            alerts.Pending(),
            backup is null ? null : new BackupView(backup.FinishedAt, backup.Result, backup.LastSuccessAt, backup.SizeBytes, backup.Copy));
    }

    // An unplugged disk can make the reads hang: they run aside and are given up after the probe timeout of the health checks.
    private async Task<DiskStatus> MeasureAsync(string name, string directory, Func<bool> isReachable, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(() => Measure(name, directory, isReachable), cancellationToken)
                .WaitAsync(healthSettings.Value.StorageProbeTimeout, clock, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // The disk is reported as unreachable. The storage health check says the same and raises the alert.
            return new DiskStatus(name, Reachable: false, FreeBytes: null, TotalBytes: null);
        }
    }

    private DiskStatus Measure(string name, string directory, Func<bool> isReachable) =>
        isReachable()
            ? new DiskStatus(name, Reachable: true, disks.GetAvailableBytes(directory), disks.GetTotalBytes(directory))
            : new DiskStatus(name, Reachable: false, FreeBytes: null, TotalBytes: null);
}

/// <summary>What <c>GET /api/v1/status</c> answers.</summary>
/// <param name="Status">The worst state of the health checks: <c>Healthy</c>, <c>Degraded</c> or <c>Unhealthy</c>.</param>
/// <param name="UptimeSeconds">Seconds since the server started.</param>
/// <param name="DataDisk">The disk of the data folder, which holds the database.</param>
/// <param name="StorageLocations">The disk of each storage location, by its name.</param>
/// <param name="Alerts">The alerts raised whose problem has not ended.</param>
/// <param name="Backup">The last run of <c>tidholdctl backup</c>, or null when none has run (ADR 0050).</param>
internal sealed record ServerStatus(
    string Version,
    string Status,
    DateTimeOffset StartedAt,
    long UptimeSeconds,
    IReadOnlyList<CheckView> Checks,
    DiskStatus DataDisk,
    IReadOnlyList<DiskStatus> StorageLocations,
    AccountCounts Accounts,
    IReadOnlyList<PendingAlert> Alerts,
    BackupView? Backup);

/// <summary>Space on one disk. The values are null when the disk cannot be reached or the system cannot tell.</summary>
internal sealed record DiskStatus(string Name, bool Reachable, long? FreeBytes, long? TotalBytes)
{
    public long? UsedBytes => TotalBytes - FreeBytes;
}

/// <summary>Accounts of people, of which <paramref name="Active"/> are not disabled, and service accounts apart.</summary>
internal sealed record AccountCounts(int People, int Active, int ServiceAccounts);

/// <summary>
/// The last backup, without its destination, which only the administration shows: <paramref name="Result"/> is
/// <c>succeeded</c>, <c>failed</c> or <c>check-failed</c>, and <paramref name="LastSuccessAt"/> the end of the last copy
/// that passed its check.
/// </summary>
internal sealed record BackupView(DateTimeOffset FinishedAt, string Result, DateTimeOffset? LastSuccessAt, long SizeBytes, string? Copy);
