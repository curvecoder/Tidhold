using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Localization;
using Tidhold.Server.Security;

namespace Tidhold.Server.Links;

/// <summary>The steps every public link request shares: open the link, resolve the path below it, answer with a page.</summary>
internal sealed class PublicLinkVisit(
    PublicLinkReader reader,
    ClientFailureRecorder failures,
    FileAccessPolicy policy,
    FileNameRules rules,
    ServerTexts texts,
    IOptions<PublicLinksOptions> options)
{
    /// <summary>The texts of the pages in the language the visitor's browser asks for.</summary>
    public LinkPageText TextOf(HttpContext context) => new(texts, texts.LanguageOf(context.Request));

    /// <summary>
    /// The link the token opens, or the page that refuses it. An unknown token is logged but not counted against the address:
    /// a 256-bit token cannot be guessed, and any page can make a visitor's browser request a dead link.
    /// </summary>
    public async Task<(PublicLink? Link, IResult? Refusal)> OpenAsync(HttpContext context, string token)
    {
        var link = await reader.FindAsync(token, context.RequestAborted).ConfigureAwait(false);
        if (link is null)
        {
            failures.Log(context, SecurityEventKind.PublicLinkNotFound, LoggedPath(context, token));
            return (null, NotFound(context));
        }

        return (link, null);
    }

    /// <summary>What names the address of the visitor in the locks and counts of failed passwords.</summary>
    public string AddressKeyOf(HttpContext context) => failures.KeyOf(context);

    /// <summary>A page that asks to wait, or nothing when the address may try a password.</summary>
    public IResult? AddressLocked(HttpContext context) =>
        failures.RetryAfter(context) is { } wait ? TooManyAttempts(context, wait) : null;

    public IResult TooManyAttempts(HttpContext context, TimeSpan wait)
    {
        context.Response.Headers.RetryAfter = ((long)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        var t = TextOf(context);
        return Page(context, StatusCodes.Status429TooManyRequests, PublicLinkPageRenderer.Message(t, t.T("Too many attempts"), t.T("Wait a few minutes before trying again.")));
    }

    /// <summary>
    /// The entry <paramref name="path"/> names below a folder link, or the file of a file link (which takes no path). Nothing
    /// when the path is not valid, leaves the link or no longer matches what the link was made for.
    /// </summary>
    public async Task<(FileAccessGrant? Target, RelativePath Path)> ResolveAsync(HttpContext context, PublicLink link, string? path)
    {
        var (folder, relative) = link.IsFolder ? (link.Path, RelativePath.Parse(path, rules).Path) : FileLinkParts(link.Path, path);
        if (relative is null)
        {
            return (null, RelativePath.Root);
        }

        var decision = await policy.ResolveForLinkAsync(link.OwnerId, folder, relative, context.RequestAborted).ConfigureAwait(false);
        if (decision.Grant is not { } grant || (!link.IsFolder && Directory.Exists(grant.FullPath)))
        {
            return (null, relative);
        }

        return (grant, link.IsFolder ? relative : RelativePath.Root);
    }

    public void RecordPasswordFailure(HttpContext context, string token) =>
        failures.RecordFailure(context, SecurityEventKind.PublicLinkPasswordFailed, LoggedPath(context, token));

    public IResult NotFound(HttpContext context)
    {
        var t = TextOf(context);
        return Page(context, StatusCodes.Status404NotFound, PublicLinkPageRenderer.Message(t, t.T("This link does not work"), t.T("The link is wrong, has expired or was revoked. Ask the person who sent it for a new one.")));
    }

    /// <summary>A page that no cache keeps, no search engine lists and no link leaves with its address.</summary>
    public IResult Page(HttpContext context, int statusCode, string html)
    {
        KeepPrivate(context);
        return Results.Content(html, "text/html; charset=utf-8", Encoding.UTF8, statusCode);
    }

    /// <summary>The address of every link response holds the token: a cached copy or a listed page would hand the link to others.</summary>
    public void KeepPrivate(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Robots-Tag"] = options.Value.RobotsTag;
    }

    // The security log must not hand out working links: the token is replaced by a short fingerprint that still tells
    // attempts on the same link apart.
    private static string LoggedPath(HttpContext context, string token)
    {
        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)))[..8];
        return (context.Request.Path.Value ?? "/").Replace(token, $"~{fingerprint}", StringComparison.Ordinal);
    }

    private (string Folder, RelativePath? Path) FileLinkParts(string linkPath, string? path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            return (string.Empty, null);
        }

        var slash = linkPath.LastIndexOf('/');
        return slash < 0 ? (string.Empty, RelativePath.Parse(linkPath, rules).Path) : (linkPath[..slash], RelativePath.Parse(linkPath[(slash + 1)..], rules).Path);
    }
}
