using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Health;

/// <summary>Reports the server as not ready when it can no longer write to its data directory.</summary>
internal sealed partial class DataDirectoryHealthCheck(
    IOptions<StorageOptions> options,
    ILogger<DataDirectoryHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var directory = options.Value.DataDirectory;
        try
        {
            await DataDirectoryProbe.WriteAsync(directory, cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogDataDirectoryNotWritable(logger, directory, exception);
            return HealthCheckResult.Unhealthy("The data directory is not writable.");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The data directory {DataDirectory} is not writable")]
    private static partial void LogDataDirectoryNotWritable(ILogger logger, string dataDirectory, Exception exception);
}
