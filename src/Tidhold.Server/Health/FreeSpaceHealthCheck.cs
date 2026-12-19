using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Health;

/// <summary>
/// Reports Degraded, not Unhealthy, when the disk runs low: the server still serves reads,
/// and the administrator gets warned before uploads start failing.
/// </summary>
internal sealed class FreeSpaceHealthCheck(IOptions<StorageOptions> options, IFreeSpaceReader reader) : IHealthCheck
{
    private const long BytesPerMegabyte = 1024 * 1024;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var available = reader.GetAvailableBytes(settings.DataDirectory);
        if (available is null)
        {
            return Task.FromResult(HealthCheckResult.Degraded("The free space of the data disk cannot be read."));
        }

        var availableMegabytes = available.Value / BytesPerMegabyte;
        var data = new Dictionary<string, object>(StringComparer.Ordinal) { ["availableMegabytes"] = availableMegabytes };
        if (availableMegabytes < settings.MinimumFreeSpaceMegabytes)
        {
            return Task.FromResult(HealthCheckResult.Degraded(
                string.Create(CultureInfo.InvariantCulture, $"{availableMegabytes} MB left on the data disk, below the {settings.MinimumFreeSpaceMegabytes} MB set in {StorageOptions.SectionName}:MinimumFreeSpaceMegabytes."),
                data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy(data: data));
    }
}
