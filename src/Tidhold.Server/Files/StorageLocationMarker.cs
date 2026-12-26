using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// Puts a file on the disk of each storage location that names the location. On Linux the folder a disk is mounted on still
/// exists, empty, when the disk is not there: without the marker, every file would look deleted, and new ones would be written
/// on the wrong disk (ADR 0059).
/// </summary>
internal sealed partial class StorageLocationMarker(TidholdDbContext database, ILogger<StorageLocationMarker> logger)
{
    /// <summary>Path of the file that proves the disk of the location is the one in place.</summary>
    public static string PathOf(StorageLocation location) => Path.Combine(location.RootPath, $".tidhold-location-{location.Id:N}");

    /// <summary>Writes the marker of a location that is being created, before its row is saved.</summary>
    public static void Write(StorageLocation location)
    {
        File.WriteAllText(PathOf(location), $"Tidhold storage location {location.Id}. Do not delete this file: without it, Tidhold takes the disk for missing.\n");
        location.Marker = StorageMarker.Written;
    }

    /// <summary>
    /// Marks the locations made by a version that wrote no marker. Only a disk that holds a known home is marked: an empty
    /// folder may be the one an absent disk is mounted on.
    /// </summary>
    /// <param name="atStart">
    /// Whether the server starts. A location none of whose homes is on the disk is then taken for absent, before a request
    /// creates them again in its place. Later, a home may only be about to be created.
    /// </param>
    /// <param name="cancellationToken">Stops the work.</param>
    public async Task MarkKnownDisksAsync(bool atStart, CancellationToken cancellationToken)
    {
        var unmarked = await database.StorageLocations.Where(location => location.Marker != StorageMarker.Written).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var location in unmarked)
        {
            var homes = await database.UserHomes.Where(home => home.LocationId == location.Id).Select(home => home.Folder).ToListAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                Mark(location, homes.ConvertAll(folder => Path.Combine(location.RootPath, folder)), atStart);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The location works as it did before markers existed, and the others are still looked at. The next start, or
                // the next request of a synchronisation client, tries again.
                LogNotMarked(exception, location.RootPath);
            }

            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static void Mark(StorageLocation location, List<string> homes, bool atStart)
    {
        if (!Directory.Exists(location.RootPath) || homes.Count == 0)
        {
            return;
        }

        // An awaited location receives nothing, so a home that shows there came with its disk, even empty. One that was never
        // awaited may be a mount point where requests created empty homes.
        var isKnownDisk = location.Marker == StorageMarker.Awaited ? homes.Exists(Directory.Exists) : homes.Exists(HoldsFiles);
        if (isKnownDisk)
        {
            Write(location);
        }
        else if (atStart && !homes.Exists(Directory.Exists))
        {
            location.Marker = StorageMarker.Awaited;
        }
    }

    private static bool HoldsFiles(string folder) => Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The file that identifies the disk of {Path} could not be written. The next start tries again.")]
    private partial void LogNotMarked(Exception exception, string path);
}

/// <summary>Marks the disks of older storage locations at start, before any request is served.</summary>
internal sealed partial class StorageLocationMarkerStartup(IServiceScopeFactory scopes, ILogger<StorageLocationMarkerStartup> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            try
            {
                await scope.ServiceProvider.GetRequiredService<StorageLocationMarker>().MarkKnownDisksAsync(atStart: true, cancellationToken).ConfigureAwait(false);
                var locations = await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
                foreach (var location in locations.Where(location => Directory.Exists(location.RootPath) && !StorageLocationCatalog.IsAvailable(location)))
                {
                    if (location.Marker == StorageMarker.Awaited)
                    {
                        LogAbsentDisk(location.RootPath);
                    }
                    else
                    {
                        LogWrongDisk(location.RootPath, StorageLocationMarker.PathOf(location));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DbException or DbUpdateException)
            {
                // A disk that fails to answer must not stop the server for the accounts of the other disks.
                LogCheckFailed(exception);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Error, Message = "{Path} holds none of the homes it should: its disk is not mounted. Mount it, then restart Tidhold. Its files stay unavailable until then.")]
    private partial void LogAbsentDisk(string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Path} is not the disk Tidhold knows: {Marker} is missing. Mount the disk, or create that empty file if this is the right disk. Its files stay unavailable until then.")]
    private partial void LogWrongDisk(string path, string marker);

    [LoggerMessage(Level = LogLevel.Error, Message = "The disks of the storage locations could not be checked at start.")]
    private partial void LogCheckFailed(Exception exception);
}
