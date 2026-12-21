using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Removes the partial files that uploads cut off by a stop or a crash left in the storage locations.</summary>
internal sealed partial class UploadLeftoverCleaner(TidholdDbContext database, ILogger<UploadLeftoverCleaner> logger)
{
    private const string UploadsFolder = ".uploads";

    /// <summary>Deletes every partial file. Call it only while no upload runs, at start.</summary>
    public async Task RemoveLeftoversAsync(CancellationToken cancellationToken)
    {
        var locations = await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var uploads in locations.Where(StorageLocationCatalog.IsAvailable).Select(location => Path.Combine(location.RootPath, UploadsFolder)))
        {
            if (!Directory.Exists(uploads))
            {
                continue;
            }

            foreach (var leftover in Directory.EnumerateFiles(uploads, "*.part"))
            {
                File.Delete(leftover);
                LogLeftoverRemoved(leftover);
            }

            // A WebDAV copy of a folder stages it here, with the copier's own folder of partial files beside it.
            foreach (var leftover in Directory.EnumerateDirectories(uploads).Where(IsPartialFolder))
            {
                FolderTreeRemover.Delete(leftover);
                LogLeftoverRemoved(leftover);
            }
        }
    }

    private static bool IsPartialFolder(string path) =>
        path.EndsWith(".part", StringComparison.Ordinal) || path.EndsWith(".part" + HomeMoveCopier.PartsSuffix, StringComparison.Ordinal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Path}, left by an upload that did not finish.")]
    private partial void LogLeftoverRemoved(string path);
}

/// <summary>Runs <see cref="UploadLeftoverCleaner"/> once at start, before any request is served.</summary>
internal sealed class UploadLeftoverStartup(IServiceScopeFactory scopes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await scope.ServiceProvider.GetRequiredService<UploadLeftoverCleaner>().RemoveLeftoversAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
