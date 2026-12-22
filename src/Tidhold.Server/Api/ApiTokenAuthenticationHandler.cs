using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Security;

namespace Tidhold.Server.Api;

/// <summary>
/// An API token sent as <c>Authorization: Bearer</c> (ADR 0041). A wrong, expired or revoked token counts against the address
/// like a wrong sign-in and is written to the security log, and a blocked address is refused without a check.
/// </summary>
internal sealed class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemes,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiTokenStore store,
    ClientFailureRecorder failures) : AuthenticationHandler<AuthenticationSchemeOptions>(schemes, logger, encoder)
{
    public const string SchemeName = "ApiToken";

    /// <summary>Claim holding the id of the token, which tells a token request apart from a session.</summary>
    public const string TokenIdClaim = "tidhold:api-token";

    /// <summary>Claim holding the rights of the token, as the number of <see cref="ApiScopes"/>.</summary>
    public const string ScopesClaim = "tidhold:api-scopes";

    private const string BearerPrefix = "Bearer ";

    /// <summary>Whether the request carries a Bearer token, whatever its value.</summary>
    public static bool CarriesToken(HttpRequest request) => request.Headers.Authorization.ToString().StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the request was signed in with an API token rather than a session of the interface.</summary>
    public static bool IsTokenRequest(ClaimsPrincipal user) => string.Equals(user.Identity?.AuthenticationType, SchemeName, StringComparison.Ordinal) && user.HasClaim(claim => string.Equals(claim.Type, TokenIdClaim, StringComparison.Ordinal));

    /// <summary>The rights of a request signed in with a token, none for any other request.</summary>
    public static ApiScopes ScopesOf(ClaimsPrincipal user) =>
        IsTokenRequest(user) && int.TryParse(user.FindFirst(ScopesClaim)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var scopes) ? (ApiScopes)scopes : ApiScopes.None;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!CarriesToken(Request))
        {
            return AuthenticateResult.NoResult();
        }

        if (failures.RetryAfter(Context) is not null)
        {
            failures.RecordBlocked(Context);
            return AuthenticateResult.Fail("Too many failed attempts from this address.");
        }

        var token = Request.Headers.Authorization.ToString()[BearerPrefix.Length..].Trim();
        var grant = await store.VerifyAsync(token, Context.Connection.RemoteIpAddress, Context.RequestAborted).ConfigureAwait(false);
        if (grant is null)
        {
            failures.RecordFailure(Context, SecurityEventKind.ApiTokenRejected);
            return AuthenticateResult.Fail("The token is unknown, expired, revoked, or not valid from this network.");
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, grant.User.Id.ToString()),
                new Claim(ClaimTypes.Name, grant.User.UserName ?? string.Empty),
                new Claim(TokenIdClaim, grant.TokenId.ToString()),
                new Claim(ScopesClaim, ((int)grant.Scopes).ToString(CultureInfo.InvariantCulture)),
            ],
            SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
        return Task.CompletedTask;
    }
}
