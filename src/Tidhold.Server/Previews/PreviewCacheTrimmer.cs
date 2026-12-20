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
        RemoveLeftovers();
        using var timer = new PeriodicTimer(thumbnails.Value.CacheTrimInterval, clock);
        do
        {
            Trim(PreviewCache.Thumbnails, thumbnails.Value.CacheMaximumBytes);
            Trim(PreviewCache.Documents, previews.Value.CacheMaximumBytes);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Removes the work folders a stopped server left behind: they hold copies of users' files outside any quota. No
    /// thumbnail or conversion has started yet when this runs.
    /// </summary>
    private void RemoveLeftovers()
    {
        var work = cache.Folder(PreviewCache.Work);
        if (!work.Exists)
        {
            return;
        }

        foreach (var folder in work.EnumerateDirectories())
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogLeftover(logger, folder.FullName, exception.Message);
            }
        }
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "The work folder {Folder} left by a stopped server could not be removed: {Reason}")]
    private static partial void LogLeftover(ILogger logger, string folder, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The cache {Folder} could not be trimmed: {Reason}")]
    private static partial void LogTrimFailed(ILogger logger, string folder, string reason);
}
