using Microsoft.Extensions.Options;

namespace Tidhold.Server.Previews;

/// <summary>Keeps the thumbnail and document caches within their sizes, in the background.</summary>
internal sealed partial class PreviewCacheTrimmer(
    PreviewCache cache,
    IOptions<ThumbnailsOptions> thumbnails,
    IOptions<PreviewsOptions> previews,
    TimeProvider clock,
    ILogger<PreviewCacheTrimmer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(thumbnails.Value.CacheTrimInterval, clock);
        do
        {
            Trim(PreviewCache.Thumbnails, thumbnails.Value.CacheMaximumBytes);
            Trim(PreviewCache.Documents, previews.Value.CacheMaximumBytes);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private void Trim(string kind, long maximumBytes)
    {
        var folder = cache.Folder(kind);
        try
        {
            var deleted = PreviewCache.Trim(folder, maximumBytes);
            if (deleted > 0)
            {
                LogTrimmed(logger, deleted, folder.FullName);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogTrimFailed(logger, folder.FullName, exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} old files from {Folder} to keep the cache within its size.")]
    private static partial void LogTrimmed(ILogger logger, int count, string folder);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The cache {Folder} could not be trimmed: {Reason}")]
    private static partial void LogTrimFailed(ILogger logger, string folder, string reason);
}
