using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Links;

/// <summary>What a visitor without an account reaches through a link (ADR 0010).</summary>
internal static class PublicLinkPages
{
    public static async Task<IResult> ShowAsync(HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, FileNameRules rules, IOptions<FilesOptions> files)
    {
        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null)
        {
            return refusal ?? visit.NotFound(context);
        }

        if (!unlock.IsOpen(context, link))
        {
            return visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.PasswordForm(token, error: null));
        }

        var (target, relative) = await visit.ResolveAsync(context, link, path).ConfigureAwait(false);
        if (target is null)
        {
            return visit.NotFound(context);
        }

        if (Directory.Exists(target.FullPath))
        {
            var title = relative.IsRoot ? link.Path[(link.Path.LastIndexOf('/') + 1)..] : relative.Name;
            var (entries, truncated) = FolderEntryReader.Read(new DirectoryInfo(target.FullPath), relative, rules, files.Value.MaximumListingEntries);
            return visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.Folder(token, relative, title, entries, truncated));
        }

        var file = new FileInfo(target.FullPath);
        if (!file.Exists)
        {
            return visit.NotFound(context);
        }

        var downloadPath = link.IsFolder ? relative.Value : null;
        return visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.File(token, downloadPath, file));
    }

    public static async Task<IResult> DownloadAsync(HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, PublicLinkReader reader)
    {
        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null)
        {
            return refusal ?? visit.NotFound(context);
        }

        if (!unlock.IsOpen(context, link))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.PasswordForm(token, "Enter the password first."));
        }

        var (target, relative) = await visit.ResolveAsync(context, link, path).ConfigureAwait(false);
        var file = target is null ? null : new FileInfo(target.FullPath);
        if (file is not { Exists: true })
        {
            return visit.NotFound(context);
        }

        if (!await reader.TryCountDownloadAsync(link.Id, context.RequestAborted).ConfigureAwait(false))
        {
            return visit.Page(context, StatusCodes.Status410Gone, PublicLinkPageRenderer.Message("No downloads left", "This link has been used as many times as its owner allowed."));
        }

        // Same rules as for users (an opaque attachment, so that no stored file runs in this origin), without ranges: a
        // download split into ranges would escape the count.
        visit.KeepPrivate(context);
        return TypedResults.PhysicalFile(file.FullName, "application/octet-stream", fileDownloadName: relative.IsRoot ? file.Name : relative.Name, enableRangeProcessing: false);
    }

    public static async Task<IResult> ArchiveAsync(HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, PublicLinkReader reader, FolderArchiveWriter writer)
    {
        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null)
        {
            return refusal ?? visit.NotFound(context);
        }

        if (!unlock.IsOpen(context, link))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.PasswordForm(token, "Enter the password first."));
        }

        var (target, relative) = await visit.ResolveAsync(context, link, path).ConfigureAwait(false);
        var folder = target is null ? null : new DirectoryInfo(target.FullPath);
        if (folder is not { Exists: true })
        {
            return visit.NotFound(context);
        }

        // The whole archive counts as one download, like a file: a limit of three lets three people take the folder.
        if (!await reader.TryCountDownloadAsync(link.Id, context.RequestAborted).ConfigureAwait(false))
        {
            return visit.Page(context, StatusCodes.Status410Gone, PublicLinkPageRenderer.Message("No downloads left", "This link has been used as many times as its owner allowed."));
        }

        visit.KeepPrivate(context);
        return writer.Archive(folder, relative, relative.IsRoot ? folder.Name : relative.Name, context.RequestAborted);
    }

    public static async Task<IResult> UnlockAsync(
        HttpContext context,
        string token,
        PublicLinkVisit visit,
        PublicLinkUnlock unlock,
        PublicLinkPasswordGuard guard,
        IPasswordHasher<PublicLink> hasher,
        IOptions<PublicLinksOptions> options)
    {
        if (!IsSameSite(context.Request))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.Message("This form was sent from another site", "Open the link and enter the password on this page."));
        }

        if (visit.AddressLocked(context) is { } wait)
        {
            return wait;
        }

        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null)
        {
            return refusal ?? visit.NotFound(context);
        }

        if (link.PasswordHash is null)
        {
            return Back(token);
        }

        if (guard.RetryAfter(link.Id) is { } locked)
        {
            return visit.TooManyAttempts(context, locked);
        }

        var password = await ReadPasswordAsync(context, options.Value).ConfigureAwait(false);
        if (password is not null && hasher.VerifyHashedPassword(link, link.PasswordHash, password) != PasswordVerificationResult.Failed)
        {
            unlock.Open(context, link);
            return Back(token);
        }

        guard.RecordFailure(link.Id);
        visit.RecordPasswordFailure(context, token);
        return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.PasswordForm(token, "This password is not right."));
    }

    private static IResult Back(string token) => new SeeOther($"/s/{Uri.EscapeDataString(token)}");

    // A post from another site is refused before it can count as a failure against the visitor's address. Browsers send
    // Sec-Fetch-Site, which decides alone: under Referrer-Policy no-referrer they send "Origin: null" even from this site.
    // Older browsers send only Origin. A client that sends neither is not a browser driven by another site.
    private static bool IsSameSite(HttpRequest request)
    {
        var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();
        if (fetchSite.Length > 0)
        {
            return string.Equals(fetchSite, "same-origin", StringComparison.Ordinal);
        }

        var origin = request.Headers.Origin.ToString();
        return origin.Length == 0 || string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string?> ReadPasswordAsync(HttpContext context, PublicLinksOptions options)
    {
        if (!context.Request.HasFormContentType || context.Request.ContentLength is not { } length || length > options.UnlockFormMaximumBytes)
        {
            return null;
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
        return form["password"].ToString() is { Length: > 0 } password && password.Length <= options.PasswordMaximumLength ? password : null;
    }

    /// <summary>A 303 to the link page, so that reloading it does not post the password again.</summary>
    private sealed class SeeOther(string location) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = StatusCodes.Status303SeeOther;
            httpContext.Response.Headers[HeaderNames.Location] = location;
            return Task.CompletedTask;
        }
    }
}
