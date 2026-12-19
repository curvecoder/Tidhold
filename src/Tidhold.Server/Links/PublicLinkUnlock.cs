using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Links;

/// <summary>
/// The cookie that keeps a password-protected link open after the right password (ADR 0010). One cookie per link, its content
/// protected and bound to the link id, so that a cookie of one link never opens another.
/// </summary>
internal sealed class PublicLinkUnlock(IDataProtectionProvider protection, IOptions<PublicLinksOptions> links, IOptions<AccountOptions> accounts, TimeProvider clock)
{
    private const string Purpose = "Tidhold.PublicLinks.Unlock";

    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector(Purpose).ToTimeLimitedDataProtector();

    /// <summary>Whether the visitor may use the link: it has no password, or the visitor gave it recently.</summary>
    public bool IsOpen(HttpContext context, PublicLink link)
    {
        if (link.PasswordHash is null)
        {
            return true;
        }

        if (context.Request.Cookies[CookieName(link)] is not { Length: > 0 } value)
        {
            return false;
        }

        try
        {
            return string.Equals(_protector.Unprotect(value, out var expiresAt), Id(link), StringComparison.Ordinal) && expiresAt > clock.GetUtcNow();
        }
        catch (CryptographicException)
        {
            // A cookie from before a key change, an expired one, or one made up by the visitor: the password is asked again.
            return false;
        }
    }

    public void Open(HttpContext context, PublicLink link)
    {
        var lifetime = links.Value.UnlockLifetime;
        context.Response.Cookies.Append(CookieName(link), _protector.Protect(Id(link), clock.GetUtcNow() + lifetime), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,

            // Lax, not Strict: the link is usually opened from a mail or a chat on another site.
            SameSite = SameSiteMode.Lax,
            Path = "/",
            MaxAge = lifetime,
            IsEssential = true,
        });
    }

    private string CookieName(PublicLink link) => $"{accounts.Value.CookieNamePrefix}-link-{Id(link)}";

    private static string Id(PublicLink link) => link.Id.ToString("N", CultureInfo.InvariantCulture);
}
