namespace Tidhold.Server.Api;

/// <summary>Endpoint metadata: an API token with <see cref="Scope"/> may call this route under <c>/api/v1</c> (ADR 0041).</summary>
internal sealed record RequiredApiScope(ApiScopes Scope);

/// <summary>
/// Endpoint metadata: only a session of the interface may call this route, never an API token. A route of <c>/api</c> carries
/// either this or <see cref="RequiredApiScope"/>, and a test fails on one that carries neither.
/// </summary>
internal sealed class CookieOnlyRoute
{
    public static readonly CookieOnlyRoute Instance = new();

    private CookieOnlyRoute()
    {
    }
}

/// <summary>Marks the routes of <c>/api</c> with what an API token may do there.</summary>
internal static class ApiTokenAccess
{
    /// <summary>Opens the route to API tokens that carry <paramref name="scope"/>.</summary>
    public static TBuilder RequireScope<TBuilder>(this TBuilder builder, ApiScopes scope)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(new RequiredApiScope(scope));

    /// <summary>Keeps the route to the sessions of the interface.</summary>
    public static TBuilder CookieOnly<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(CookieOnlyRoute.Instance);
}
