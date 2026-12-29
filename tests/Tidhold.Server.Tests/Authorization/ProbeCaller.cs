using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Api;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests.Authorization;

/// <summary>Who calls the routes in the authorization tests.</summary>
public enum CallerKind
{
    /// <summary><c>bob</c>, another account, signed in in a browser.</summary>
    Session,

    /// <summary><c>bob</c> with an API token that carries every right.</summary>
    Token,

    /// <summary><c>cleo</c>, who may read ana's shared folder and nothing else.</summary>
    Grantee,

    /// <summary>A browser with no session.</summary>
    Anonymous,
}

/// <summary>A caller of the authorization tests, with the markers it may never read.</summary>
internal sealed class ProbeCaller : IAsyncDisposable
{
    private readonly HttpClient _client;
    private readonly ApiSession? _session;
    private readonly CallerKind _kind;

    private ProbeCaller(CallerKind kind, HttpClient client, ApiSession? session, Guid userId)
    {
        _kind = kind;
        _client = client;
        _session = session;
        UserId = userId;
    }

    public Guid UserId { get; }

    public static async Task<ProbeCaller> CreateAsync(TidholdServerFactory factory, OwnerEstate estate, CallerKind kind, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case CallerKind.Session:
                var bob = await ShareTestSession.SignInAsync(factory, "bob");
                await OwnerEstate.MirrorAsync(bob, cancellationToken);
                return new ProbeCaller(kind, bob.Api.Client, bob.Api, bob.UserId) { Mirror = bob, Factory = factory };
            case CallerKind.Token:
                var owner = await ShareTestSession.SignInAsync(factory, "bob");
                await OwnerEstate.MirrorAsync(owner, cancellationToken);
                var (_, secret) = await owner.Api.CreateTokenAsync([.. OwnerEstate.UserScopes]);
                return new ProbeCaller(kind, factory.BearerClient(secret), owner.Api, owner.UserId) { Mirror = owner, Factory = factory };
            case CallerKind.Grantee:
                await OwnerEstate.MirrorAsync(estate.Grantee, cancellationToken);
                return new ProbeCaller(kind, estate.Grantee.Api.Client, session: null, estate.Grantee.UserId) { GranteeSession = estate.Grantee.Api, Mirror = estate.Grantee, Factory = factory };
            default:
                var visitor = await ApiSession.StartAsync(factory, cancellationToken);
                return new ProbeCaller(kind, visitor.Client, visitor, Guid.Empty);
        }
    }

    /// <summary>
    /// <c>bob</c> with an API token that carries <paramref name="scopes"/> alone, and his own files at ana's paths, so that a
    /// route that ignored the rights of the token would find something to answer with.
    /// </summary>
    public static async Task<ProbeCaller> TokenWithAsync(TidholdServerFactory factory, IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        var owner = await ShareTestSession.SignInAsync(factory, "bob");
        await OwnerEstate.MirrorAsync(owner, cancellationToken);
        var (_, secret) = await owner.Api.CreateTokenAsync([.. scopes]);
        return new ProbeCaller(CallerKind.Token, factory.BearerClient(secret), owner.Api, owner.UserId) { Mirror = owner, Factory = factory };
    }

    private ApiSession? GranteeSession { get; init; }

    private ShareTestSession? Mirror { get; init; }

    private TidholdServerFactory? Factory { get; init; }

    /// <summary>Puts back the caller's own files at ana's paths, which the probes of the previous route may have moved.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (Mirror is null || Factory is null)
        {
            return;
        }

        // A probe may have protected them too, and a protected file cannot be put back.
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var folders = scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ProtectedFolders;
            await folders.Where(folder => folder.OwnerId == Mirror.UserId).ExecuteDeleteAsync(cancellationToken);
        }

        await OwnerEstate.MirrorAsync(Mirror, cancellationToken);
    }

    /// <summary>
    /// The markers this caller may not read in the answer to <paramref name="probe"/>: everything of ana's, except the shared
    /// folder and the file shared alone for cleo and the folder of the public link through the public link's own routes.
    /// </summary>
    public IEnumerable<string> ForbiddenMarkers(RouteProbe probe)
    {
        var allowed = new List<string>();
        if (_kind == CallerKind.Grantee)
        {
            allowed.Add(OwnerEstate.SharedMarker);
            allowed.Add(OwnerEstate.SharedFileMarker);
        }

        if (probe.Url.StartsWith("/s/", StringComparison.Ordinal))
        {
            allowed.Add(OwnerEstate.LinkedMarker);
        }

        return OwnerEstate.PrivateMarkers.Append(OwnerEstate.SharedMarker).Append(OwnerEstate.SharedFileMarker).Append(OwnerEstate.LinkedMarker).Except(allowed, StringComparer.Ordinal);
    }

    public Task<ProbeAnswer> SendAsync(RouteProbe probe, CancellationToken cancellationToken)
    {
        var session = _session ?? GranteeSession;
        if (_kind == CallerKind.Token && probe.Url.StartsWith("/api/", StringComparison.Ordinal) && !probe.Url.StartsWith("/api/v1/", StringComparison.Ordinal))
        {
            // Tokens are accepted under /api/v1 alone, which serves the same routes (ADR 0041).
            probe = probe with { Url = "/api/v1/" + probe.Url["/api/".Length..] };
        }

        return ProbeAnswer.SendAsync(_client, probe, request =>
        {
            if (_kind == CallerKind.Token || session is null)
            {
                return;
            }

            request.Headers.Add("Origin", "https://localhost");
            request.Headers.Add(ApiSession.AntiforgeryHeader, session.AntiforgeryToken);
        }, cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        if (_kind == CallerKind.Token)
        {
            _client.Dispose();
        }

        if (_kind != CallerKind.Grantee)
        {
            _session?.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
