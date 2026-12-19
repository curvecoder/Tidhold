using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Tidhold.Server.Security;

namespace Tidhold.Server.Network;

internal static class RateLimitingRegistration
{
    private const string ExemptPartition = "exempt";

    public static IServiceCollection AddTidholdRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .Validate(options => options.PermitLimit > 0, $"The setting {RateLimitingOptions.SectionName}:PermitLimit must be greater than zero.")
            .Validate(options => options.Window > TimeSpan.Zero, $"The setting {RateLimitingOptions.SectionName}:Window must be greater than zero.")
            .Validate(
                options => Array.TrueForAll(options.ExemptPaths, IsUsableExemptPath),
                $"Every entry of {RateLimitingOptions.SectionName}:ExemptPaths must start with '/' and name a path; an empty entry or '/' alone would turn the limit off.")
            .Validate(
                options => options.Ipv6PrefixLength is >= 1 and <= 128,
                $"The setting {RateLimitingOptions.SectionName}:Ipv6PrefixLength must be between 1 and 128.")
            .ValidateOnStart();

        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((limiter, settings) =>
            {
                var limits = settings.Value;

                // Invalid entries stop the start through validation; they are skipped here because the pipeline is built before it runs.
                var exemptPaths = limits.ExemptPaths.Where(IsUsableExemptPath).Select(path => new PathString(path)).ToArray();
                var retryAfter = ((long)Math.Ceiling(limits.Window.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

                limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    Array.Exists(exemptPaths, path => context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase))
                        ? RateLimitPartition.GetNoLimiter(ExemptPartition)
                        : RateLimitPartition.GetFixedWindowLimiter(
                            ClientPartition.KeyFor(context.Connection.RemoteIpAddress, limits.Ipv6PrefixLength),
                            _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PermitLimit, Window = limits.Window, QueueLimit = 0 }));
                limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                limiter.OnRejected = (rejection, _) =>
                {
                    RecordRejection(rejection.HttpContext, retryAfter);
                    return ValueTask.CompletedTask;
                };
            });

        return services;
    }

    private static bool IsUsableExemptPath(string path) => path.Length > 1 && path[0] == '/';

    private static void RecordRejection(HttpContext context, string retryAfter)
    {
        context.Response.Headers.RetryAfter = retryAfter;
        context.RequestServices.GetRequiredService<ISecurityEventLog>().Record(
            new SecurityEvent(SecurityEventKind.RateLimitExceeded, context.Connection.RemoteIpAddress, context.Request.Path.Value ?? "/"));
    }
}
