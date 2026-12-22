namespace Tidhold.Server.Api;

/// <summary>
/// The stable API: <c>/api/v1/...</c> reaches the route of the same name under <c>/api/...</c>, so both answer with the same
/// code. Only the routes open to tokens are part of it, and their published document is checked against breaking changes
/// (ADR 0041). The interface keeps calling <c>/api</c>.
/// </summary>
internal static class ApiVersionPaths
{
    public static readonly PathString Root = "/api/v1";

    /// <summary>The OpenAPI document of the stable API, served at its own address and not rewritten.</summary>
    public static readonly PathString DocumentPath = "/api/v1/openapi.json";

    private static readonly PathString Api = "/api";

    private static readonly object VersionedKey = new();

    /// <summary>Rewrites the path before routing, and remembers that the client called the stable API.</summary>
    public static IApplicationBuilder UseTidholdApiVersionPaths(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            var path = context.Request.Path;
            if (path.StartsWithSegments(Root, StringComparison.OrdinalIgnoreCase, out var rest) && !path.Equals(DocumentPath, StringComparison.OrdinalIgnoreCase))
            {
                context.Request.Path = Api.Add(rest);
                context.Items[VersionedKey] = true;
            }

            return next(context);
        });

    /// <summary>Whether the client called <c>/api/v1</c>.</summary>
    public static bool WasVersioned(HttpContext context) => context.Items.ContainsKey(VersionedKey);
}
