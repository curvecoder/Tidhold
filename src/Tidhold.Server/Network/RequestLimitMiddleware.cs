using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using Tidhold.Server.Dav;
using Tidhold.Server.Links;
using Tidhold.Server.Localization;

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
            var seconds = (long)Math.Ceiling(settings.CurrentValue.Window.TotalSeconds);
            RateLimitingRegistration.RecordRejection(context, seconds);
            await ExplainAsync(context, seconds).ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }

    // Only for a page someone opens. The API adds its own body, and a WebDAV client reads the status.
    private static Task ExplainAsync(HttpContext context, long seconds)
    {
        var request = context.Request;
        if (!HttpMethods.IsGet(request.Method) || request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) || DavPaths.IsDav(request.Path)
            || !BrowserPage.IsWanted(request))
        {
            return Task.CompletedTask;
        }

        var texts = context.RequestServices.GetRequiredService<ServerTexts>();
        var t = new LinkPageText(texts, texts.LanguageOf(request));
        var html = PublicLinkPageRenderer.Message(
            t,
            t.T("Too many requests"),
            t.T(string.Create(CultureInfo.InvariantCulture, $"Tidhold received many requests in a short time from your account or your network, and makes them wait. Reload this page in {seconds} seconds.")),
            t.T("Nothing is lost. If this happens often, an administrator can raise the request limit."));
        context.Response.Headers.CacheControl = "no-store";
        return Results.Content(html, "text/html; charset=utf-8", Encoding.UTF8, StatusCodes.Status429TooManyRequests).ExecuteAsync(context);
    }
}
