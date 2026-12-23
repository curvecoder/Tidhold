using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Tidhold.Server.Files;
using Tidhold.Server.Links;
using Tidhold.Server.Localization;

namespace Tidhold.Server.Previews;

/// <summary>Thumbnail and preview routes, with the same access rules as the download.</summary>
internal static class PreviewEndpoints
{
    public static async Task<IResult> ThumbnailAsync(
        HttpContext context, string? path, FileRequestResolver resolver, ThumbnailMaker maker, IOptions<ThumbnailsOptions> options)
    {
        var (source, failure) = await OpenAsync(context, path, resolver).ConfigureAwait(false);
        if (source is null)
        {
            return failure;
        }

        var result = await maker.GetAsync(source, context.RequestAborted).ConfigureAwait(false);
        if (result is not { Outcome: PreviewOutcome.Ready, Path: { } thumbnail })
        {
            return Refuse(context, result, options.Value.BusyRetryAfter, "This file has no thumbnail.");
        }

        context.Response.Headers.CacheControl = "private, no-cache";
        return TypedResults.PhysicalFile(thumbnail, "image/webp", lastModified: LastModified(source), entityTag: EntityTag(source, $"{options.Value.Size:x}"));
    }

    public static async Task<IResult> PreviewAsync(
        HttpContext context, string? path, FileRequestResolver resolver, DocumentPreviewer previewer, IOptions<PreviewsOptions> options)
    {
        var (source, failure) = await OpenAsync(context, path, resolver).ConfigureAwait(false);
        if (source is null)
        {
            return failure;
        }

        var result = await previewer.GetAsync(source, context.RequestAborted).ConfigureAwait(false);
        if (result is not { Outcome: PreviewOutcome.Ready, Path: { } preview })
        {
            // The interface opens a preview in a new tab, so a browser shows this answer to the person: a page that says
            // what happened reads better than the problem details an application gets.
            return AcceptsHtml(context.Request)
                ? RefusalPage(context, result, options.Value.BusyRetryAfter)
                : Refuse(context, result, options.Value.BusyRetryAfter, "This file has no preview.");
        }

        // Shown by the browser's own PDF viewer. Only content that starts like a PDF gets here, sent as application/pdf with
        // nosniff (security headers), so that no stored file can be shown as HTML in the application's origin.
        context.Response.Headers.CacheControl = "private, no-cache";
        // The embedder policy guards pages that run scripts. Whether a browser's built-in PDF viewer still loads under it
        // varies, and the PDF runs none of Tidhold's scripts.
        context.Response.Headers.Remove("Cross-Origin-Embedder-Policy");
        context.Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline")
        {
            FileNameStar = Path.ChangeExtension(source.Name, ".pdf"),
        }.ToString();
        return TypedResults.PhysicalFile(preview, "application/pdf", lastModified: LastModified(source), entityTag: EntityTag(source, "pdf"), enableRangeProcessing: true);
    }

    public static PreviewCapabilities Capabilities(IOptions<ThumbnailsOptions> thumbnails, IOptions<MediaTypesOptions> media, DocumentPreviewer previewer) =>
        new(thumbnails.Value.Extensions, previewer.Extensions(), media.Value.Types);

    private static async Task<(FileInfo? Source, IResult Failure)> OpenAsync(HttpContext context, string? path, FileRequestResolver resolver)
    {
        var (grant, _, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return (null, failure ?? TypedResults.NotFound());
        }

        var source = new FileInfo(grant.FullPath);
        return source.Exists
            ? (source, TypedResults.NotFound())
            : (null, TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This file does not exist."));
    }

    private static IResult Refuse(HttpContext context, PreviewResult result, TimeSpan retryAfter, string unsupported)
    {
        switch (result.Outcome)
        {
            case PreviewOutcome.Busy:
                SetRetryAfter(context, retryAfter);
                return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "The server is busy. Try again in a moment.");
            case PreviewOutcome.Failed:
                // 422 and not 500: the request is right and the server keeps working. The diagnostics give the reason.
                return TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "The preview could not be made.");
            default:
                return TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType, title: unsupported);
        }
    }

    private static IResult RefusalPage(HttpContext context, PreviewResult result, TimeSpan retryAfter)
    {
        var texts = context.RequestServices.GetRequiredService<ServerTexts>();
        var t = new LinkPageText(texts, texts.LanguageOf(context.Request));
        context.Response.Headers.CacheControl = "no-store";
        var (status, html) = result.Outcome switch
        {
            PreviewOutcome.Busy => (StatusCodes.Status503ServiceUnavailable, PublicLinkPageRenderer.Message(
                t,
                t.T("The server is busy"),
                t.T("Other previews are being made. Reload this page in a moment."))),
            PreviewOutcome.Failed => (StatusCodes.Status422UnprocessableEntity, PublicLinkPageRenderer.Message(
                t,
                t.T("The preview could not be made"),
                t.T("Tidhold could not turn this document into a PDF. You can still download it and open it on your device."),
                t.T("An administrator finds the reason in Administration, Diagnostics."))),
            _ => (StatusCodes.Status415UnsupportedMediaType, PublicLinkPageRenderer.Message(
                t,
                t.T("This file has no preview"),
                t.T("Download it to open it on your device."))),
        };
        if (result.Outcome == PreviewOutcome.Busy)
        {
            SetRetryAfter(context, retryAfter);
        }

        return Results.Content(html, "text/html; charset=utf-8", Encoding.UTF8, status);
    }

    private static void SetRetryAfter(HttpContext context, TimeSpan retryAfter) =>
        context.Response.Headers.RetryAfter = ((long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

    private static bool AcceptsHtml(HttpRequest request) =>
        request.GetTypedHeaders().Accept.Any(media => media.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase) && media.Quality is not 0);

    private static DateTimeOffset LastModified(FileInfo source) => new(source.LastWriteTimeUtc, TimeSpan.Zero);

    private static EntityTagHeaderValue EntityTag(FileInfo source, string variant) =>
        new($"\"{source.LastWriteTimeUtc.Ticks:x}-{source.Length:x}-{variant}\"");
}
