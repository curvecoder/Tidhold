using Microsoft.AspNetCore.Authentication;
using Microsoft.Net.Http.Headers;

namespace Tidhold.Server.Api;

/// <summary>
/// Signs in the <c>/api</c> requests that carry a Bearer token, then lets them through only to a route that names one of the
/// token's rights (ADR 0041). A route without a right refuses tokens: a new route stays closed until someone decides
/// otherwise. Administration and the security of the account are refused whatever a route says.
/// </summary>
internal static class ApiTokenGate
{
    private static readonly PathString Api = "/api";

    // Never open to a token, even if a route of them were given a right by mistake: what a stolen token must never reach.
    private static readonly PathString[] ClosedPrefixes = ["/api/admin", "/api/account", "/api/auth", "/api/setup"];

    /// <summary>After authentication, so that a session cookie is already read, and before the request limit counts the account.</summary>
    public static IApplicationBuilder UseTidholdApiTokens(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (!request.Path.StartsWithSegments(Api, StringComparison.OrdinalIgnoreCase)
                || request.Path.Equals(ApiVersionPaths.DocumentPath, StringComparison.OrdinalIgnoreCase)
                || !ApiTokenAuthenticationHandler.CarriesToken(request))
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            if (Refusal(context) is { } refusal)
            {
                await refusal.ExecuteAsync(context).ConfigureAwait(false);
                return;
            }

            var result = await context.AuthenticateAsync(ApiTokenAuthenticationHandler.SchemeName).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                await context.ChallengeAsync(ApiTokenAuthenticationHandler.SchemeName).ConfigureAwait(false);
                return;
            }

            context.User = result.Principal;
            if (ScopeRefusal(context) is { } forbidden)
            {
                await forbidden.ExecuteAsync(context).ConfigureAwait(false);
                return;
            }

            await next(context).ConfigureAwait(false);
        });

    private static IResult? Refusal(HttpContext context)
    {
        // Only the stable API takes tokens: a script written against it keeps working when the interface's routes change.
        if (!ApiVersionPaths.WasVersioned(context))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "API tokens are accepted under /api/v1 only.");
        }

        // A token request skips the anti-forgery check, which only a cookie needs. With a cookie along, it would ride on a
        // session the anti-forgery check no longer guards.
        return context.Request.Headers.ContainsKey(HeaderNames.Cookie)
            ? TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "Send an API token or a session cookie, not both.")
            : null;
    }

    private static IResult? ScopeRefusal(HttpContext context)
    {
        var required = context.GetEndpoint()?.Metadata.GetMetadata<RequiredApiScope>();
        if (required is null || IsClosed(context.Request.Path))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "This route is not open to API tokens.");
        }

        if (HasScope(context, required.Scope))
        {
            return null;
        }

        context.Response.Headers.WWWAuthenticate = "Bearer error=\"insufficient_scope\"";
        var right = ApiScopeNames.NameOf(required.Scope);
        return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: $"This token lacks the right {right}.");
    }

    private static bool HasScope(HttpContext context, ApiScopes scope) => ApiTokenAuthenticationHandler.ScopesOf(context.User).HasFlag(scope);

    private static bool IsClosed(PathString path) =>
        ClosedPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
}
