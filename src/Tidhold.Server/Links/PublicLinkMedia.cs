using System.Globalization;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Previews;

namespace Tidhold.Server.Links;

/// <summary>Thumbnails and photos, videos or music of a public link, shown in the visitor's browser (ADR 0033).</summary>
internal static class PublicLinkMedia
{
    /// <summary>
    /// Whether the link's files may be played in place or shown as thumbnails. A link with a download limit only offers
    /// downloads: a video played in ranges would otherwise be read in full without being counted, and its photos seen without.
    /// </summary>
    public static bool CanPlay(PublicLink link) => !link.IsDrop && link.DownloadLimit is null;

    public static async Task<IResult> MediaAsync(
        HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, IOptions<MediaTypesOptions> media)
    {
        var file = await OpenAsync(context, token, path, visit, unlock, CanPlay).ConfigureAwait(false);
        if (file is null || media.Value.TypeOf(file.Name) is not { } type)
        {
            return visit.NotFound(context);
        }

        // The address holds the token: no cache, the browser's own included, keeps the file or the address.
        return MediaEndpoints.Serve(context, file, type, "no-store");
    }

    public static async Task<IResult> ThumbnailAsync(
        HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, ThumbnailMaker maker, IOptions<ThumbnailsOptions> thumbnails)
    {
        var file = await OpenAsync(context, token, path, visit, unlock, CanPlay).ConfigureAwait(false);
        if (file is null || !thumbnails.Value.Extensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase))
        {
            return visit.NotFound(context);
        }

        var result = await maker.GetAsync(file, context.RequestAborted).ConfigureAwait(false);
        if (result is { Outcome: PreviewOutcome.Busy })
        {
            context.Response.Headers.RetryAfter = ((long)Math.Ceiling(thumbnails.Value.BusyRetryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (result is not { Outcome: PreviewOutcome.Ready, Path: { } thumbnail })
        {
            return visit.NotFound(context);
        }

        visit.KeepPrivate(context);
        return TypedResults.PhysicalFile(thumbnail, "image/webp");
    }

    // The same steps as a download: an open link of the right kind, its password entered, a file below it.
    private static async Task<FileInfo?> OpenAsync(
        HttpContext context, string token, string? path, PublicLinkVisit visit, PublicLinkUnlock unlock, Func<PublicLink, bool> allows)
    {
        var (link, _) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null || !allows(link) || !unlock.IsOpen(context, link))
        {
            return null;
        }

        var (target, _) = await visit.ResolveAsync(context, link, path).ConfigureAwait(false);
        var file = target is null ? null : new FileInfo(target.FullPath);
        return file is { Exists: true } ? file : null;
    }
}
