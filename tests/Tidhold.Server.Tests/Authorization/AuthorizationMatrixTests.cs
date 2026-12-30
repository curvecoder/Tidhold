using AwesomeAssertions;

namespace Tidhold.Server.Tests.Authorization;

/// <summary>
/// Calls every route of the server, as someone other than its owner, with the identifiers and paths of what the account
/// <c>ana</c> owns. Whatever a route answers, nothing of ana's may come back and nothing of ana's may change. The routes are
/// read from the endpoint table, so a route added later is tried here without anyone writing a probe for it.
/// </summary>
public sealed class AuthorizationMatrixTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Routes that end or change the caller's own session go last, so that every other route is called signed in.
    private static readonly string[] SessionEnding = ["/api/setup", "/api/auth/sign-in", "/api/auth/passkey", "/api/auth/link", "/api/account/password", "/api/auth/", "/api/account/sign-out-everywhere"];

    // These routes check a code or a credential that only a real authenticator, phone or mailbox produces, so a probe can
    // only ever be refused as invalid. Every other route must answer something else than 400 at least once, which proves
    // that the probes reach the checks of who may do what instead of stopping at a body the route cannot read.
    private static readonly string[] OnlyInvalidByNature =
    [
        "POST /api/account/authenticator/enable",
        "POST /api/account/passkeys/",
        "POST /api/account/reauthentication",
        "POST /api/activity/delivery/confirm",

        // Called last, once sign-out has ended the caller's session. It only ever acts on the caller's own sessions.
        "POST /api/account/sign-out-everywhere",
    ];

    // A thousand requests from one address would meet the rate limit long before the last route, which tells nothing about
    // who may call what.
    private static readonly Dictionary<string, string> Settings = new(StringComparer.Ordinal)
    {
        ["Tidhold:RateLimiting:PermitLimit"] = "100000",
    };

    [Theory]
    [InlineData(CallerKind.Session)]
    [InlineData(CallerKind.Token)]
    [InlineData(CallerKind.Grantee)]
    [InlineData(CallerKind.Anonymous)]
    public async Task EveryRoute_CalledBySomeoneElse_NeitherRevealsNorChangesWhatTheOwnerHas(CallerKind kind)
    {
        using var factory = new TidholdServerFactory(Settings);
        using var estate = await OwnerEstate.CreateAsync(factory, Token);
        await using var caller = await ProbeCaller.CreateAsync(factory, estate, kind, Token);
        var before = await estate.SnapshotAsync(Token);

        var answers = await CallEveryRouteAsync(factory, estate, caller);

        var revealed = answers.Select(answer => (Answer: answer, Markers: answer.Revealed(caller.ForbiddenMarkers(answer.Probe))))
            .Where(entry => entry.Markers.Count > 0)
            .Select(entry => $"{entry.Answer} revealed {string.Join(',', entry.Markers)}");
        revealed.Should().BeEmpty();
        (await estate.SnapshotAsync(Token)).Should().Be(before, "no route may change what ana owns when someone else calls it");
        answers.GroupBy(answer => answer.Probe.Route, StringComparer.Ordinal)
            .Where(route => route.All(answer => answer.Status is 400 or 415) && !OnlyInvalidByNature.Contains(route.Key, StringComparer.Ordinal))
            .Select(route => route.Key)
            .Should().BeEmpty("a route that refuses every probe as invalid was never tested for who may call it");
        answers.Where(answer => answer.Probe.Route.Contains(" /api/admin", StringComparison.Ordinal) && answer.Succeeded)
            .Select(answer => answer.ToString()).Should().BeEmpty("none of these callers is an administrator");
        answers.Where(answer => answer.Status >= 500).Select(answer => answer.ToString()).Should().BeEmpty("a request someone else makes must never break the server");
    }

    private static async Task<List<ProbeAnswer>> CallEveryRouteAsync(TidholdServerFactory factory, OwnerEstate estate, ProbeCaller caller)
    {
        var routes = RouteProbes.Routes(factory.Services)
            .OrderBy(route => Array.FindIndex(SessionEnding, prefix => route.Pattern.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();
        var answers = new List<ProbeAnswer>();
        foreach (var route in routes)
        {
            // The routes that end the session come last, and after them the caller can no longer put its files back.
            if (!SessionEnding.Any(prefix => route.Pattern.StartsWith(prefix, StringComparison.Ordinal)))
            {
                await caller.RefreshAsync(Token);
            }

            foreach (var probe in RouteProbes.For(route, estate, caller.UserId))
            {
                answers.Add(await caller.SendAsync(probe, Token));
            }
        }

        return answers;
    }
}
