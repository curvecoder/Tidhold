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
            .PostConfigure(options => options.ExemptPaths ??= ["/health"])
            .Validate(options => options.PermitLimit > 0, $"The setting {RateLimitingOptions.SectionName}:PermitLimit must be greater than zero.")
            .Validate(options => options.Window > TimeSpan.Zero, $"The setting {RateLimitingOptions.SectionName}:Window must be greater than zero.")
            .ValidateOnStart();

        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((limiter, settings) =>
            {
                var limits = settings.Value;
                var exemptPaths = (limits.ExemptPaths ?? []).Select(path => new PathString(path)).ToArray();
                var retryAfter = ((long)Math.Ceiling(limits.Window.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

                limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    Array.Exists(exemptPaths, path => context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase))
                        ? RateLimitPartition.GetNoLimiter(ExemptPartition)
                        : RateLimitPartition.GetFixedWindowLimiter(
                            ClientAddressFormatter.Format(context.Connection.RemoteIpAddress),
                            _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PermitLimit, Window = limits.Window, QueueLimit = 0 }));
                limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                limiter.OnRejected = (rejection, _) => RecordRejectionAsync(rejection.HttpContext, retryAfter);
            });

        return services;
    }

    private static ValueTask RecordRejectionAsync(HttpContext context, string retryAfter)
    {
        context.Response.Headers.RetryAfter = retryAfter;

        // The event is written even if the client drops the connection: aborting must not hide an attack from fail2ban.
        // Only the shutdown of the host cancels it.
        var stopping = context.RequestServices.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        var securityLog = context.RequestServices.GetRequiredService<ISecurityEventLog>();
        return securityLog.WriteAsync(
            new SecurityEvent(SecurityEventKind.RateLimitExceeded, context.Connection.RemoteIpAddress, context.Request.Path.Value ?? "/"),
            stopping);
    }
}
