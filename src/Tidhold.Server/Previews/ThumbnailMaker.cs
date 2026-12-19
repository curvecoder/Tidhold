using Microsoft.Extensions.Options;
using NetVips;

namespace Tidhold.Server.Previews;

/// <summary>Makes and caches thumbnails with libvips, within the limits of ADR 0011.</summary>
internal sealed partial class ThumbnailMaker(
    IOptions<ThumbnailsOptions> options,
    PreviewCache cache,
    [FromKeyedServices(ThumbnailMaker.GateKey)] WorkGate gate,
    ILogger<ThumbnailMaker> logger)
{
    public const string GateKey = "thumbnails";

    public bool HasThumbnail(string fileName) =>
        options.Value.Extensions.Contains(System.IO.Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    public async Task<PreviewResult> GetAsync(FileInfo source, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!HasThumbnail(source.Name) || source.Length > settings.SourceMaximumBytes)
        {
            return PreviewResult.Unsupported;
        }

        var target = cache.PathOf(PreviewCache.Thumbnails, source, $"{settings.Size}|{settings.Quality}", ".webp");
        if (cache.TryTouch(target))
        {
            return PreviewResult.Ready(target);
        }

        using var slot = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        if (slot is null)
        {
            return PreviewResult.Busy;
        }

        // Another request may have made it while this one waited for a slot.
        if (cache.TryTouch(target))
        {
            return PreviewResult.Ready(target);
        }

        return await Task.Run(() => Make(source.FullName, target, settings), cancellationToken).ConfigureAwait(false);
    }

    private PreviewResult Make(string source, string target, ThumbnailsOptions settings)
    {
        try
        {
            // One open file for every step: a user who replaces the file meanwhile cannot get another content past the
            // loader and pixel checks.
            using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var loader = Image.FindLoadStream(stream);
            if (stream.Length > settings.SourceMaximumBytes || loader is null || !settings.Loaders.Contains(loader, StringComparer.Ordinal))
            {
                return PreviewResult.Unsupported;
            }

            stream.Position = 0;
            using (var header = Image.NewFromStream(stream, access: Enums.Access.Sequential, failOn: Enums.FailOn.Error))
            {
                if ((long)header.Width * header.Height > settings.MaximumPixels)
                {
                    return PreviewResult.Unsupported;
                }
            }

            stream.Position = 0;
            using var thumbnail = Image.ThumbnailStream(stream, settings.Size, height: settings.Size, size: Enums.Size.Down, failOn: Enums.FailOn.Error);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target) ?? ".");

            // Written aside then moved, so that a request never reads half a thumbnail.
            var part = $"{target[..^".webp".Length]}.{Guid.NewGuid():N}.part.webp";
            thumbnail.WriteToFile($"{part}[Q={settings.Quality},keep=none]");
            File.Move(part, target, overwrite: true);
            return PreviewResult.Ready(target);
        }
        catch (VipsException exception)
        {
            LogUnreadable(logger, source, exception.Message);
            return PreviewResult.Unsupported;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotWritten(logger, source, exception.Message);
            return PreviewResult.Unsupported;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No thumbnail for {Path}: libvips could not read it ({Reason}).")]
    private static partial void LogUnreadable(ILogger logger, string path, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No thumbnail for {Path}: the source or the cache could not be used ({Reason}).")]
    private static partial void LogNotWritten(ILogger logger, string path, string reason);
}
