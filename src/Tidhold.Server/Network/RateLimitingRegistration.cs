using System.Globalization;
using System.Security.Claims;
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

        services.AddSingleton<UserRequestLimits>();
        services.AddHostedService<UserRequestLimitsLoader>();
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptionsMonitor<RateLimitingOptions>, UserRequestLimits>((limiter, settings, own) =>
            {
                limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => PartitionFor(context, settings.CurrentValue, own));
                limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                limiter.OnRejected = (rejection, _) =>
                {
                    RecordRejection(rejection.HttpContext, settings.CurrentValue.Window);
                    return ValueTask.CompletedTask;
                };
            });

        return services;
    }

    private static bool IsUsableExemptPath(string path) => path.Length > 1 && path[0] == '/';

    /// <summary>
    /// Signed-in requests count against the account, with its own limit when an administrator gave one; the others against
    /// the address. The limit and window are part of the key, so a changed setting applies to the next request.
    /// </summary>
    private static RateLimitPartition<string> PartitionFor(HttpContext context, RateLimitingOptions limits, UserRequestLimits own)
    {
        // Invalid entries stop the start through validation; they are skipped here because the pipeline is built before it runs.
        if (limits.ExemptPaths.Where(IsUsableExemptPath).Any(path => context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase)))
        {
            return RateLimitPartition.GetNoLimiter(ExemptPartition);
        }

        var permits = limits.PermitLimit;
        string client;
        if (Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            permits = own.Of(userId) ?? permits;
            client = $"user:{userId:N}";
        }
        else
        {
            client = ClientPartition.KeyFor(context.Connection.RemoteIpAddress, limits.Ipv6PrefixLength);
        }

        var window = limits.Window;
        return RateLimitPartition.GetFixedWindowLimiter(
            string.Create(CultureInfo.InvariantCulture, $"{client}|{permits}|{window.Ticks}"),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 });
    }

    private static void RecordRejection(HttpContext context, TimeSpan window)
    {
        context.Response.Headers.RetryAfter = ((long)Math.Ceiling(window.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        context.RequestServices.GetRequiredService<ISecurityEventLog>().Record(
            new SecurityEvent(SecurityEventKind.RateLimitExceeded, context.Connection.RemoteIpAddress, context.Request.Path.Value ?? "/"));
    }
}
