using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Security;

namespace Tidhold.Server.Dav;

/// <summary>
/// HTTP Basic with an app password, the only sign-in <c>/dav/</c> accepts (ADR 0027). A wrong password counts against the
/// address like a wrong sign-in, and a blocked address is refused without a check.
/// </summary>
internal sealed class AppPasswordAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemes,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AppPasswordStore store,
    ClientFailureRecorder failures,
    IOptions<DavOptions> options) : AuthenticationHandler<AuthenticationSchemeOptions>(schemes, logger, encoder)
{
    public const string SchemeName = "AppPassword";

    /// <summary>What comes before the credentials in the <c>Authorization</c> header.</summary>
    internal const string BasicPrefix = "Basic ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(BasicPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        if (failures.RetryAfter(Context) is not null)
        {
            failures.RecordBlocked(Context);
            return AuthenticateResult.Fail("Too many failed attempts from this address.");
        }

        if (ReadCredentials(header[BasicPrefix.Length..]) is not var (userName, password))
        {
            failures.RecordFailure(Context, SecurityEventKind.AppPasswordFailed);
            return AuthenticateResult.Fail("The credentials are not valid Basic credentials.");
        }

        var verified = await store.VerifyAsync(userName, password, Context.RequestAborted).ConfigureAwait(false);
        if (verified is not { User: var user })
        {
            failures.RecordFailure(Context, SecurityEventKind.AppPasswordFailed, new Credential($"{userName}:{password}"));
            return AuthenticateResult.Fail("Wrong user name or app password.");
        }

        List<Claim> claims = [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.UserName ?? userName)];
        if (verified.Folder is { } folder)
        {
            claims.Add(new Claim(DavFolderLimit.ClaimType, folder));
            if (verified.FolderDetached)
            {
                claims.Add(new Claim(DavFolderLimit.DetachedClaimType, bool.TrueString));
            }
        }

        if (verified.Scope == AppPasswordScope.Calendars)
        {
            claims.Add(new Claim(AppPasswordScopes.ClaimType, AppPasswordScopes.CalendarsText));
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = $"Basic realm=\"{options.Value.Realm}\", charset=\"UTF-8\"";
        return Task.CompletedTask;
    }

    /// <summary>The user name and password of a Basic <c>Authorization</c> value, read before anyone is signed in.</summary>
    internal static (string UserName, string Password)? ReadCredentials(string encoded)
    {
        Span<byte> bytes = new byte[encoded.Length];
        if (!Convert.TryFromBase64String(encoded.Trim(), bytes, out var length))
        {
            return null;
        }

        var text = Encoding.UTF8.GetString(bytes[..length]);
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 ? (text[..colon], text[(colon + 1)..]) : null;
    }
}
