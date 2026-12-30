using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Passwords;
using Tidhold.Server.Previews;

namespace Tidhold.Server.Links;

/// <summary>What a visitor without an account reaches through a link (ADR 0010).</summary>
internal static class PublicLinkPages
{
    public static async Task<IResult> ShowAsync(
        HttpContext context,
        string token,
        string? path,
        PublicLinkVisit visit,
        PublicLinkUnlock unlock,
        FileNameRules rules,
        IOptions<FilesOptions> files,
        IOptions<ThumbnailsOptions> thumbnails,
        IOptions<MediaTypesOptions> media)
    {
        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null)
        {
            return refusal ?? visit.NotFound(context);
        }

        var t = visit.TextOf(context);
        if (!unlock.IsOpen(context, link))
        {
            return visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.PasswordForm(t, token, error: null));
        }

        var (target, relative) = await visit.ResolveAsync(context, link, link.IsDrop ? null : path).ConfigureAwait(false);
        if (target is null)
        {
            return visit.NotFound(context);
        }

        if (link.IsDrop)
        {
            return Directory.Exists(target.FullPath)
                ? visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.DropForm(t, token, LinkName(link), PublicLinkDrop.RemainingBytes(link), error: null))
                : visit.NotFound(context);
        }

        if (Directory.Exists(target.FullPath))
        {
            var title = relative.IsRoot ? LinkName(link) : relative.Name;
            var (entries, truncated) = FolderEntryReader.Read(new DirectoryInfo(target.FullPath), relative, rules, files.Value.MaximumListingEntries);
            var kinds = PublicLinkMedia.CanPlay(link) ? new LinkFileKinds(thumbnails.Value.Extensions, media.Value) : new LinkFileKinds([], null);
            return visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.Folder(t, token, relative, title, entries, truncated, kinds));
        }

        var file = new FileInfo(target.FullPath);
        if (!file.Exists)
        {
            return visit.NotFound(context);
        }

        var downloadPath = link.IsFolder ? relative.Value : null;
        var playable = PublicLinkMedia.CanPlay(link) && media.Value.TypeOf(file.Name) is not null;
        return visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.File(t, token, downloadPath, file, playable));
    }

    public static async Task<IResult> DownloadAsync(HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, PublicLinkReader reader)
    {
        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null || link.IsDrop)
        {
            // A drop link never reads the folder: its files are the owner's and the other visitors'.
            return refusal ?? visit.NotFound(context);
        }

        var t = visit.TextOf(context);
        if (!unlock.IsOpen(context, link))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.PasswordForm(t, token, t.T("Enter the password first.")));
        }

        var (target, relative) = await visit.ResolveAsync(context, link, path).ConfigureAwait(false);
        var file = target is null ? null : new FileInfo(target.FullPath);
        if (file is not { Exists: true })
        {
            return visit.NotFound(context);
        }

        if (!await reader.TryCountDownloadAsync(link.Id, context.RequestAborted).ConfigureAwait(false))
        {
            return visit.Page(context, StatusCodes.Status410Gone, PublicLinkPageRenderer.Message(t, t.T("No downloads left"), t.T("This link has been used as many times as its owner allowed.")));
        }

        // Same rules as for users (an opaque attachment, so that no stored file runs in this origin), without ranges: a
        // download split into ranges would escape the count.
        visit.KeepPrivate(context);
        return TypedResults.PhysicalFile(file.FullName, "application/octet-stream", fileDownloadName: relative.IsRoot ? file.Name : relative.Name, enableRangeProcessing: false);
    }

    public static async Task<IResult> ArchiveAsync(HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, PublicLinkReader reader, FolderArchiveWriter writer)
    {
        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null || link.IsDrop)
        {
            // A drop link never reads the folder: its files are the owner's and the other visitors'.
            return refusal ?? visit.NotFound(context);
        }

        var t = visit.TextOf(context);
        if (!unlock.IsOpen(context, link))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.PasswordForm(t, token, t.T("Enter the password first.")));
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
            return visit.Page(context, StatusCodes.Status410Gone, PublicLinkPageRenderer.Message(t, t.T("No downloads left"), t.T("This link has been used as many times as its owner allowed.")));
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
        IOptions<PublicLinksOptions> options,
        PasswordHashingGate hashing,
        CredentialCheckGate gate,
        TidholdDbContext database)
    {
        var t = visit.TextOf(context);
        if (!IsSameSite(context.Request))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.Message(t, t.T("This form was sent from another site"), t.T("Open the link and enter the password on this page.")));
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

        var password = await ReadPasswordAsync(context, options.Value).ConfigureAwait(false);
        try
        {
            // One password at a time per address and per link, as at sign-in, and the locks are read once inside: a burst of
            // guesses would otherwise pass them all before the first failure is counted.
            var allowance = hashing.StartWait();
            using var slot = await gate.EnterAsync(visit.AddressKeyOf(context), link.Id.ToString(), allowance, context.RequestAborted).ConfigureAwait(false);
            if (Locked(context, visit, guard, link) is { } locked)
            {
                return locked;
            }

            if (password is not null
                && await hashing.RunAsync(() => VerifyAndRehashAsync(link, password, hasher, database, context.RequestAborted), allowance, context.RequestAborted).ConfigureAwait(false) != PasswordVerificationResult.Failed)
            {
                unlock.Open(context, link);
                return Back(token);
            }

            guard.RecordFailure(link.Id);
            visit.RecordPasswordFailure(context, token);
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.PasswordForm(t, token, t.T("This password is not right.")));
        }
        catch (PasswordHashingBusyException busy)
        {
            // The password was not checked: nothing is counted against the link or the address, the visitor is asked to retry.
            context.Response.Headers.RetryAfter = ((long)busy.RetryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
            return visit.Page(context, StatusCodes.Status503ServiceUnavailable, PublicLinkPageRenderer.Message(t, t.T("The server is busy"), t.T("Try again in a moment.")));
        }
    }

    private static IResult? Locked(HttpContext context, PublicLinkVisit visit, PublicLinkPasswordGuard guard, PublicLink link) =>
        visit.AddressLocked(context) ?? (guard.RetryAfter(link.Id) is { } wait ? visit.TooManyAttempts(context, wait) : null);

    // A hash made before Argon2id, or with a lower cost than the settings, is replaced once the right password is known. The
    // update only applies if nobody changed the hash in the meantime.
    private static async Task<PasswordVerificationResult> VerifyAndRehashAsync(
        PublicLink link,
        string password,
        IPasswordHasher<PublicLink> hasher,
        TidholdDbContext database,
        CancellationToken cancellationToken)
    {
        var stored = link.PasswordHash ?? string.Empty;
        var verified = hasher.VerifyHashedPassword(link, stored, password);
        if (verified == PasswordVerificationResult.SuccessRehashNeeded)
        {
            var replaced = hasher.HashPassword(link, password);
            await database.PublicLinks
                .Where(candidate => candidate.Id == link.Id && candidate.PasswordHash == stored)
                .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.PasswordHash, replaced), cancellationToken)
                .ConfigureAwait(false);
        }

        return verified;
    }

    /// <summary>Name of the file or folder a link opens.</summary>
    internal static string LinkName(PublicLink link) => link.Path[(link.Path.LastIndexOf('/') + 1)..];

    private static IResult Back(string token) => new SeeOther($"/s/{Uri.EscapeDataString(token)}");

    // A post from another site is refused before it can count as a failure against the visitor's address. Browsers send
    // Sec-Fetch-Site, which decides alone: under Referrer-Policy no-referrer they send "Origin: null" even from this site.
    // Older browsers send only Origin. A client that sends neither is not a browser driven by another site.
    internal static bool IsSameSite(HttpRequest request)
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
