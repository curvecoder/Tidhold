using Microsoft.AspNetCore.Antiforgery;
using Tidhold.Server.Api;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Requires the anti-forgery token in a header on every API request that changes state. ASP.NET Core only checks it for
/// form posts by itself. The interface sends JSON, so a forged cross-site request would otherwise ride on the session cookie.
/// </summary>
internal static class AntiforgeryHeaderCheck
{
    public const string HeaderName = "X-XSRF-TOKEN";

    public static IApplicationBuilder UseAntiforgeryHeaderCheck(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            // A request signed in with an API token carries no cookie, which the token gate checks, so no other site can make
            // a browser send it (ADR 0041).
            if (!context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                || IsSafe(context.Request.Method)
                || ApiTokenAuthenticationHandler.IsTokenRequest(context.User))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
            if (!await antiforgery.IsRequestValidAsync(context).ConfigureAwait(false))
            {
                await TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "The anti-forgery token is missing or does not match this session. Reload the page.")
                    .ExecuteAsync(context).ConfigureAwait(false);
                return;
            }

            await next(context).ConfigureAwait(false);
        });

    private static bool IsSafe(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
}
