using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Files;

/// <summary>The storage locations, with the first one created on first use in the data directory.</summary>
internal sealed class StorageLocationCatalog(
    TidholdDbContext database,
    IOptions<FilesOptions> files,
    IOptions<StorageOptions> storage,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Whether the disk of a location can be reached now. A removed disk or a lost network share cannot, even when the empty
    /// folder it was mounted on is still there: the marker tells them apart.
    /// </summary>
    public static bool IsAvailable(StorageLocation location) =>
        Directory.Exists(location.RootPath) && (location.Marker == StorageMarker.None || File.Exists(StorageLocationMarker.PathOf(location)));

    /// <summary>The location where new homes go, created with its folder when no location exists yet.</summary>
    public async Task<StorageLocation> GetDefaultAsync(CancellationToken cancellationToken)
    {
        if (await database.StorageLocations.FirstOrDefaultAsync(location => location.IsDefault, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return existing;
        }

        var settings = files.Value;
        var root = Path.GetFullPath(Path.Combine(storage.Value.DataDirectory, settings.DefaultLocationFolder));
        Directory.CreateDirectory(root);
        var created = new StorageLocation
        {
            Id = Guid.NewGuid(),
            Name = settings.DefaultLocationName,
            RootPath = root,
            IsDefault = true,
            CreatedAt = timeProvider.GetUtcNow(),
        };
        StorageLocationMarker.Write(created);
        database.StorageLocations.Add(created);
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return created;
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            // Two first requests raced to create the default location. The other one won, so its row is the default.
            database.Entry(created).State = EntityState.Detached;
            File.Delete(StorageLocationMarker.PathOf(created));
            return await database.StorageLocations.FirstAsync(location => location.IsDefault, cancellationToken).ConfigureAwait(false);
        }
    }
}
