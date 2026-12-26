using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Administration;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Files;

/// <summary>Storage locations as an administrator manages them: list, declare, choose the default, remove an unused one.</summary>
internal static class StorageLocationEndpoints
{
    public static RouteGroupBuilder MapStorageLocationEndpoints(this RouteGroupBuilder administration)
    {
        var locations = administration.MapGroup("/storage-locations");
        locations.MapGet(string.Empty, ListAsync);
        locations.MapPost(string.Empty, AddAsync);
        locations.MapPost("/{id:guid}/default", MakeDefaultAsync);
        locations.MapDelete("/{id:guid}", RemoveAsync);

        return administration;
    }

    private static async Task<IResult> ListAsync(HttpContext context, TidholdDbContext database, StorageLocationCatalog catalog)
    {
        await catalog.GetDefaultAsync(context.RequestAborted).ConfigureAwait(false);
        var locations = await database.StorageLocations.AsNoTracking()
            .OrderBy(location => location.Name)
            .Select(location => new { Location = location, HomeCount = database.UserHomes.Count(home => home.LocationId == location.Id) })
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);

        return TypedResults.Ok(locations.Select(entry => new StorageLocationSummary(
            entry.Location.Id,
            entry.Location.Name,
            entry.Location.RootPath,
            entry.Location.IsDefault,
            StorageLocationCatalog.IsAvailable(entry.Location),
            entry.HomeCount)));
    }

    private static async Task<IResult> AddAsync(
        HttpContext context,
        StorageLocationRequest request,
        TidholdDbContext database,
        StorageLocationCatalog catalog,
        TimeProvider timeProvider,
        IOptions<FilesOptions> files,
        IOptions<StorageOptions> storage,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length == 0 || name.Length > files.Value.LocationNameMaximumLength || name.Any(char.IsControl))
        {
            return Invalid($"The name must have 1 to {files.Value.LocationNameMaximumLength} characters, without control characters.");
        }

        var (root, error) = StorageFolder.Read(request.RootPath);
        if (root is null)
        {
            return Invalid(error);
        }

        await catalog.GetDefaultAsync(context.RequestAborted).ConfigureAwait(false);
        var existing = await database.StorageLocations.AsNoTracking().Select(location => location.RootPath).ToListAsync(context.RequestAborted).ConfigureAwait(false);
        // The preview cache holds thumbnails and PDF of every user's files. Read by key so that this module does not depend
        // on the previews module. Its default place is inside the data directory, already protected.
        string?[] application =
        [
            storage.Value.DataDirectory, environment.ContentRootPath, environment.WebRootPath, AppContext.BaseDirectory,
            configuration["Tidhold:Previews:CacheDirectory"],
        ];
        if (StorageFolder.FindForbiddenOverlap(root, [.. application.OfType<string>().Where(folder => folder.Length > 0), .. existing]) is { } forbidden)
        {
            return Conflict(forbidden);
        }

        if (await StorageFolder.ProbeAsync(root, context.RequestAborted).ConfigureAwait(false) is { } unwritable)
        {
            return Invalid(unwritable);
        }

        var location = new StorageLocation { Id = Guid.NewGuid(), Name = name, RootPath = root, CreatedAt = timeProvider.GetUtcNow() };
        StorageLocationMarker.Write(location);
        database.StorageLocations.Add(location);
        try
        {
            await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            File.Delete(StorageLocationMarker.PathOf(location));
            return Conflict("Another storage location has this name.");
        }

        return TypedResults.Created($"/api/admin/storage-locations/{location.Id}", new StorageLocationCreated(location.Id));
    }

    private static async Task<IResult> MakeDefaultAsync(HttpContext context, Guid id, TidholdDbContext database)
    {
        if (await database.StorageLocations.FindAsync([id], context.RequestAborted).ConfigureAwait(false) is not { } chosen)
        {
            return TypedResults.NotFound();
        }

        if (!StorageLocationCatalog.IsAvailable(chosen))
        {
            return Conflict("The folder of this location cannot be reached: new homes cannot be created there.");
        }

        var transaction = await database.Database.BeginTransactionAsync(context.RequestAborted).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            await database.StorageLocations.Where(location => location.IsDefault && location.Id != id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(location => location.IsDefault, false), context.RequestAborted)
                .ConfigureAwait(false);
            chosen.IsDefault = true;
            await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
            await transaction.CommitAsync(context.RequestAborted).ConfigureAwait(false);
        }

        return TypedResults.NoContent();
    }

    private static async Task<IResult> RemoveAsync(HttpContext context, Guid id, TidholdDbContext database)
    {
        if (await database.StorageLocations.FindAsync([id], context.RequestAborted).ConfigureAwait(false) is not { } location)
        {
            return TypedResults.NotFound();
        }

        if (location.IsDefault)
        {
            return Conflict("Choose another default location before removing this one.");
        }

        if (await database.UserHomes.AnyAsync(home => home.LocationId == id, context.RequestAborted).ConfigureAwait(false))
        {
            return Conflict("Users have their home in this location: move them before removing it.");
        }

        if (await database.HomeMoves.AnyAsync(
                move => (move.SourceLocationId == id || move.TargetLocationId == id) && move.State <= HomeMove.LastActiveState, context.RequestAborted)
            .ConfigureAwait(false))
        {
            return Conflict("A move of a home from or to this location is under way: wait for its end or cancel it.");
        }

        // Their trash may be on any location: one that cannot be reached is kept while deleted accounts wait for their removal.
        var deleted = await database.DeletedAccounts.AsNoTracking()
            .Select(account => new { account.Id, account.UserId, account.LocationId })
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        if (deleted.Exists(account => account.LocationId == id)
            || (deleted.Count > 0 && !StorageLocationCatalog.IsAvailable(location))
            || deleted.Exists(account => AccountDeletionService.HoldsFilesOf(location.RootPath, account.Id, account.UserId)))
        {
            return Conflict("Files of deleted accounts are kept in this location: remove them in the administration first.");
        }

        if (await database.TrashItems.AnyAsync(item => item.LocationId == id, context.RequestAborted).ConfigureAwait(false)
            || await database.FileVersions.AnyAsync(version => version.LocationId == id, context.RequestAborted).ConfigureAwait(false))
        {
            return Conflict("Deleted files are still in the trash of this location, or earlier versions of files are kept there: users must restore or delete them, or wait until they expire.");
        }

        // Only the row goes, with the history of the moves from or to it: the folder and anything in it stay on the disk.
        database.StorageLocations.Remove(location);
        try
        {
            await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            return Conflict("A home was created in this location meanwhile.");
        }

        return TypedResults.NoContent();
    }

    private static IResult Invalid(string? detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest, title: "The storage location is not valid.");

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: "The storage location cannot be changed this way.");
}
