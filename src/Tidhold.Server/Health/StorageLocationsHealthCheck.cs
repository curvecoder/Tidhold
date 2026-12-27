using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Health;

/// <summary>
/// Reports Degraded when a storage location cannot be reached or runs low. It is not part of readiness: an unplugged
/// archive disk must not make an update roll back, but the administrator is told (ADR 0023).
/// </summary>
internal sealed class StorageLocationsHealthCheck(
    TidholdDbContext database,
    IFreeSpaceReader reader,
    IOptions<StorageOptions> options,
    IOptions<HealthSettings> health,
    TimeProvider clock) : IHealthCheck
{
    private const long BytesPerMegabyte = 1024 * 1024;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var minimum = options.Value.MinimumFreeSpaceMegabytes;
        var locations = await database.StorageLocations.AsNoTracking().OrderBy(location => location.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        var problems = new List<string>();
        foreach (var location in locations)
        {
            try
            {
                // The look at the folder and the free space read do not take a token: they run aside and are given up after the timeout.
                var problem = await Task.Run(() => Probe(location, minimum), cancellationToken)
                    .WaitAsync(health.Value.StorageProbeTimeout, clock, cancellationToken).ConfigureAwait(false);
                if (problem is not null)
                {
                    problems.Add(problem);
                }
            }
            catch (TimeoutException)
            {
                problems.Add($"{location.Name} ({location.RootPath}) did not answer within {health.Value.StorageProbeTimeout}");
            }
        }

        return problems.Count == 0
            ? HealthCheckResult.Healthy($"{locations.Count} storage locations reachable.")
            : HealthCheckResult.Degraded(string.Join(". ", problems) + ".");
    }

    private string? Probe(StorageLocation location, long minimum)
    {
        var (name, root) = (location.Name, location.RootPath);

        // The empty folder an absent disk is mounted on still exists: the marker tells them apart (ADR 0059).
        if (!StorageLocationCatalog.IsAvailable(location))
        {
            return $"{name} ({root}) cannot be reached";
        }

        return reader.GetAvailableBytes(root) is { } available && available / BytesPerMegabyte < minimum
            ? $"{name} has {available / BytesPerMegabyte} MB left, below {minimum} MB"
            : null;
    }
}
