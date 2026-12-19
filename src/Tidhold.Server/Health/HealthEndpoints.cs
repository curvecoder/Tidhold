using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Tidhold.Server.Health;

internal static class HealthEndpoints
{
    private const string ReadinessTag = "ready";

    public static IServiceCollection AddTidholdHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck<DataDirectoryHealthCheck>("data-directory", tags: [ReadinessTag])
            .AddCheck<FreeSpaceHealthCheck>("free-space", tags: [ReadinessTag]);

        return services;
    }

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Liveness runs no check: a full disk must not make the supervisor restart a process that is still serving reads.
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadinessTag) });

        return endpoints;
    }
}
