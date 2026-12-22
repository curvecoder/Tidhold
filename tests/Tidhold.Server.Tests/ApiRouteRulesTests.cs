using AwesomeAssertions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Api;

namespace Tidhold.Server.Tests;

/// <summary>
/// Every <c>/api</c> route says whether a token may call it: a right, or cookie only. A route that says nothing would be closed
/// to tokens by the gate, but the rule makes the choice visible when the route is written (ADR 0041).
/// </summary>
public sealed class ApiRouteRulesTests
{
    private static readonly string[] ClosedPrefixes = ["/api/admin", "/api/account", "/api/auth", "/api/setup"];

    [Fact]
    public void Routes_UnderApi_EachDeclareARightOrCookieOnly()
    {
        var routes = ApiRoutes();

        routes.Where(route => (route.Scope is not null) == route.CookieOnly).Select(route => route.Pattern)
            .Should().BeEmpty("every /api route needs exactly one of RequireScope and CookieOnly");
    }

    [Fact]
    public void Routes_OfAdministrationAndAccountSecurity_AreNeverOpenToTokens()
    {
        var routes = ApiRoutes();

        routes.Where(route => route.Scope is not null && ClosedPrefixes.Any(prefix => route.Pattern.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .Select(route => route.Pattern)
            .Should().BeEmpty();
    }

    private static List<(string Pattern, ApiScopes? Scope, bool CookieOnly)> ApiRoutes()
    {
        using var factory = new TidholdServerFactory();
        return [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => ("/" + endpoint.RoutePattern.RawText?.TrimStart('/')).StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            .Select(endpoint => (
                "/" + endpoint.RoutePattern.RawText?.TrimStart('/') + " " + string.Join(',', endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []),
                endpoint.Metadata.GetMetadata<RequiredApiScope>()?.Scope,
                endpoint.Metadata.GetMetadata<CookieOnlyRoute>() is not null))];
    }
}
