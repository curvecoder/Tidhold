using Microsoft.Extensions.Options;

namespace Tidhold.Server.Previews;

/// <summary>
/// Makes and caches thumbnails within the limits of ADR 0011. Each image is decoded by a separate process (ADR 0018), from
/// a copy, so that neither a crafted image nor a change of the file meanwhile reaches the server.
/// </summary>
internal sealed partial class ThumbnailMaker(
    IOptions<ThumbnailsOptions> options,
    PreviewCache cache,
    ThumbnailProcess process,
    [FromKeyedServices(ThumbnailMaker.GateKey)] WorkGate gate,
    ILogger<ThumbnailMaker> logger)
{
    public const string GateKey = "thumbnails";

    private const int CopyBufferBytes = 81_920;

    private const string FailedSuffix = ".failed";

    public bool HasThumbnail(string fileName) =>
        options.Value.Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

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

        // A file the process could not read is not tried again until it changes: asked in a loop, through a public link
        // for instance, it would otherwise keep the only slot and the queue full for everyone.
        if (cache.TryTouch(target + FailedSuffix))
        {
            return PreviewResult.Unsupported;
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

        // Or have found that the image has none.
        return cache.TryTouch(target + FailedSuffix)
            ? PreviewResult.Unsupported
            : await MakeAsync(source, target, settings, cancellationToken).ConfigureAwait(false);
    }

    private void RememberFailure(string marker)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker) ?? ".");
            File.WriteAllBytes(marker, []);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotWritten(logger, marker, exception.Message);
        }
    }

    private async Task<PreviewResult> MakeAsync(FileInfo source, string target, ThumbnailsOptions settings, CancellationToken cancellationToken)
    {
        var work = Directory.CreateDirectory(Path.Combine(cache.Root, PreviewCache.Work, Guid.NewGuid().ToString("N")));
        try
        {
            var copy = Path.Combine(work.FullName, ThumbnailWorker.SourceName);
            if (!await CopyAsync(source, copy, settings.SourceMaximumBytes, cancellationToken).ConfigureAwait(false))
            {
                return PreviewResult.Unsupported;
            }

            var request = new ThumbnailRequest(settings.Size, settings.Quality, settings.MaximumPixels, settings.Loaders, settings.LibvipsThreads);
            await File.WriteAllTextAsync(Path.Combine(work.FullName, ThumbnailWorker.RequestName), System.Text.Json.JsonSerializer.Serialize(request), cancellationToken).ConfigureAwait(false);
            var run = await process.RunAsync(work.FullName, source.FullName, cancellationToken).ConfigureAwait(false);
            if (run == ThumbnailRun.Made
                && await KeepAsync(Path.Combine(work.FullName, ThumbnailWorker.OutputName), target, settings, source.FullName, cancellationToken).ConfigureAwait(false))
            {
                return PreviewResult.Ready(target);
            }

            // Only a fault of the image is remembered. A server that could not start the process, or write its cache, tries again.
            if (run != ThumbnailRun.Unavailable)
            {
                RememberFailure(target + FailedSuffix);
            }

            return PreviewResult.Unsupported;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotWritten(logger, source.FullName, exception.Message);
            return PreviewResult.Unsupported;
        }
        finally
        {
            Remove(work);
        }
    }

    /// <summary>
    /// Copies the thumbnail the process left into the cache. The work folder is hostile (ADR 0018): only a regular WebP file
    /// within the limit is kept, copied into a file the server creates, then moved whole so a request never reads half of it.
    /// </summary>
    private async Task<bool> KeepAsync(string output, string target, ThumbnailsOptions settings, string source, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
        var copy = target + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            if (!await SandboxOutput.CopyAsync(output, copy, settings.OutputMaximumBytes, cancellationToken).ConfigureAwait(false)
                || !await WebPSignature.MatchesAsync(copy, cancellationToken).ConfigureAwait(false))
            {
                LogRefused(logger, source);
                return false;
            }

            File.Move(copy, target, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(copy);
        }
    }

    /// <summary>Copies the source, or gives up and returns false when it is, or grows, beyond the limit.</summary>
    private static async Task<bool> CopyAsync(FileInfo source, string copy, long maximumBytes, CancellationToken cancellationToken)
    {
        var from = new FileStream(source.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, CopyBufferBytes, useAsync: true);
        await using (from.ConfigureAwait(false))
        {
            if (from.Length > maximumBytes)
            {
                return false;
            }

            var to = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None, CopyBufferBytes, useAsync: true);
            await using (to.ConfigureAwait(false))
            {
                var buffer = new byte[CopyBufferBytes];
                long total = 0;
                int read;
                while ((read = await from.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > maximumBytes)
                    {
                        return false;
                    }

                    await to.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }
        }

        return true;
    }

    private void Remove(DirectoryInfo work)
    {
        try
        {
            work.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogLeftover(logger, work.FullName, exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No thumbnail for {Path}: the source or the cache could not be used ({Reason}).")]
    private static partial void LogNotWritten(ILogger logger, string path, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No thumbnail for {Path}: the thumbnail process left something else than a WebP image within Tidhold:Thumbnails:OutputMaximumBytes.")]
    private static partial void LogRefused(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The thumbnail folder {Path} could not be removed: {Reason}")]
    private static partial void LogLeftover(ILogger logger, string path, string reason);
}
