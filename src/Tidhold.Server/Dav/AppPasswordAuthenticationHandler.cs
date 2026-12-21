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

    private const string BasicPrefix = "Basic ";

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

        var user = await store.VerifyAsync(userName, password, Context.RequestAborted).ConfigureAwait(false);
        if (user is null)
        {
            failures.RecordFailure(Context, SecurityEventKind.AppPasswordFailed);
            return AuthenticateResult.Fail("Wrong user name or app password.");
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.UserName ?? userName)],
            SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = $"Basic realm=\"{options.Value.Realm}\", charset=\"UTF-8\"";
        return Task.CompletedTask;
    }

    private static (string UserName, string Password)? ReadCredentials(string encoded)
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
