using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Tidhold.Server.Files;

namespace Tidhold.Server.Previews;

/// <summary>Photos, videos and music sent so that the browser shows or plays them in place (ADR 0033).</summary>
internal static class MediaEndpoints
{
    public static async Task<IResult> MediaAsync(HttpContext context, string? path, FileRequestResolver resolver, IOptions<MediaTypesOptions> media)
    {
        var (grant, _, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var file = new FileInfo(grant.FullPath);
        if (!file.Exists)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This file does not exist.");
        }

        return media.Value.TypeOf(file.Name) is { } type
            ? Serve(context, file, type, "private, no-cache")
            : TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType, title: "This file cannot be played in the browser.");
    }

    /// <summary>
    /// The file with its own type, shown in place. Only image, video and sound types get here, sent with nosniff (security
    /// headers): a browser never runs them as a page, whatever the file holds. Ranges let a video or a song be sought.
    /// </summary>
    public static IResult Serve(HttpContext context, FileInfo file, string type, string cacheControl)
    {
        context.Response.Headers.CacheControl = cacheControl;
        context.Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = file.Name }.ToString();
        var entityTag = new EntityTagHeaderValue($"\"{file.LastWriteTimeUtc.Ticks:x}-{file.Length:x}\"");
        return TypedResults.PhysicalFile(file.FullName, type, lastModified: new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero), entityTag: entityTag, enableRangeProcessing: true);
    }
}
