using AwesomeAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Tidhold.Server.Api;

namespace Tidhold.Server.Tests.Authorization;

/// <summary>
/// Calls every route that an API token may use with a token that lacks the right the route needs, and every route kept to
/// the interface with a token that carries every right. The caller is the token's own account, with files at every path the
/// probes use, so the refusal can only come from the check of the token's rights.
/// </summary>
public sealed class TokenRightsTests
{
    private static readonly Dictionary<string, string> Settings = new(StringComparer.Ordinal)
    {
        ["Tidhold:RateLimiting:PermitLimit"] = "100000",
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Rights => [.. OwnerEstate.UserScopes];

    [Theory]
    [MemberData(nameof(Rights))]
    public async Task EveryRouteNeedingARight_CalledWithATokenWithoutIt_IsRefused(string right)
    {
        using var factory = new TidholdServerFactory(Settings);
        using var estate = await OwnerEstate.CreateAsync(factory, Token);
        await using var caller = await ProbeCaller.TokenWithAsync(factory, [.. OwnerEstate.UserScopes.Where(scope => !string.Equals(scope, right, StringComparison.Ordinal))], Token);
        var routes = RouteProbes.Routes(factory.Services)
            .Where(route => route.Endpoint.Metadata.GetMetadata<RequiredApiScope>() is { } needed && string.Equals(ApiScopeNames.NameOf(needed.Scope), right, StringComparison.Ordinal))
            .ToList();

        var answers = await CallAsync(caller, routes, estate);

        routes.Should().NotBeEmpty();
        answers.Where(answer => answer.Status != StatusCodes.Status403Forbidden).Select(answer => answer.ToString())
            .Should().BeEmpty($"a token without {right} must be refused before the route does anything");
    }

    [Fact]
    public async Task EveryRouteKeptToTheInterface_CalledWithATokenWithEveryRight_IsRefused()
    {
        using var factory = new TidholdServerFactory(Settings);
        using var estate = await OwnerEstate.CreateAsync(factory, Token);
        await using var caller = await ProbeCaller.TokenWithAsync(factory, OwnerEstate.UserScopes, Token);
        var routes = RouteProbes.Routes(factory.Services)
            // A route open to anyone, such as the description of the API, answers a token as it answers a visitor.
            .Where(route => route.Pattern.StartsWith("/api/", StringComparison.Ordinal)
                && route.Endpoint.Metadata.GetMetadata<CookieOnlyRoute>() is not null
                && route.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .ToList();

        var answers = await CallAsync(caller, routes, estate);

        routes.Should().NotBeEmpty();
        answers.Where(answer => answer.Succeeded || answer.Status >= 500).Select(answer => answer.ToString())
            .Should().BeEmpty("an API token never acts through a route of the interface");
    }

    private static async Task<List<ProbeAnswer>> CallAsync(ProbeCaller caller, List<DeclaredRoute> routes, OwnerEstate estate)
    {
        var answers = new List<ProbeAnswer>();
        foreach (var route in routes)
        {
            await caller.RefreshAsync(Token);
            foreach (var probe in RouteProbes.For(route, estate, caller.UserId))
            {
                answers.Add(await caller.SendAsync(probe, Token));
            }
        }

        return answers;
    }
}
