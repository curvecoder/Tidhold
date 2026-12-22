using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Network;

/// <summary>
/// Applies the request limit of ADR 0024 with the limiter the container owns. It stands in for the framework's rate
/// limiting middleware, which also builds a limiter for endpoint policies and never disposes it. That limiter's timer
/// kept every stopped server in memory, and the tests, which start one server each, grew past 40 GB.
/// </summary>
internal sealed class RequestLimitMiddleware(RequestDelegate next, PartitionedRateLimiter<HttpContext> limiter, IOptionsMonitor<RateLimitingOptions> settings)
{
    public async Task InvokeAsync(HttpContext context)
    {
        using var lease = limiter.AttemptAcquire(context);
        if (!lease.IsAcquired)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            RateLimitingRegistration.RecordRejection(context, settings.CurrentValue.Window);
            return;
        }

        await next(context).ConfigureAwait(false);
    }
}
