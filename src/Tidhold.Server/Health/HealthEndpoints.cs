using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Health;

internal static class HealthEndpoints
{
    private const string ReadinessTag = "ready";
    private const string ReadinessCachePolicy = "readiness";

    public static IServiceCollection AddTidholdHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<HealthSettings>()
            .Bind(configuration.GetSection(HealthSettings.SectionName))
            .Validate(settings => settings.CacheDuration >= TimeSpan.Zero, $"The setting {HealthSettings.SectionName}:CacheDuration cannot be negative.")
            .Validate(settings => settings.StorageProbeTimeout > TimeSpan.Zero, $"The setting {HealthSettings.SectionName}:StorageProbeTimeout must be positive.")
            .ValidateOnStart();
        services.AddHealthChecks()
            .AddCheck<DataDirectoryHealthCheck>("data-directory", tags: [ReadinessTag])
            .AddCheck<FreeSpaceHealthCheck>("free-space", tags: [ReadinessTag])
            .AddCheck<Data.DatabaseHealthCheck>("database", tags: [ReadinessTag])
            .AddCheck<StorageLocationsHealthCheck>("storage-locations")
            .AddCheck<BackupHealthCheck>("backup");
        services.AddOutputCache();
        services.AddOptions<Microsoft.AspNetCore.OutputCaching.OutputCacheOptions>()
            .Configure<IOptions<HealthSettings>>((cache, settings) =>
                cache.AddPolicy(ReadinessCachePolicy, policy => policy.Expire(settings.Value.CacheDuration).With(_ => settings.Value.CacheDuration > TimeSpan.Zero)));

        return services;
    }

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Liveness runs no check: a full disk must not make the supervisor restart a process that is still serving reads.
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadinessTag) })
            .CacheOutput(ReadinessCachePolicy)
            .AllowAnonymous();

        return endpoints;
    }
}
