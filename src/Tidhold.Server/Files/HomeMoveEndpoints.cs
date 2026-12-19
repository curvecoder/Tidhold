using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Moves of homes between storage locations as an administrator asks for and follows them (ADR 0013).</summary>
internal static class HomeMoveEndpoints
{
    public static RouteGroupBuilder MapHomeMoveEndpoints(this RouteGroupBuilder administration)
    {
        administration.MapPost("/users/{id:guid}/home/move", StartAsync);
        var moves = administration.MapGroup("/home-moves");
        moves.MapGet(string.Empty, ListAsync);
        moves.MapPost("/{id:guid}/cancel", CancelAsync);
        moves.MapDelete("/{id:guid}/old-copy", RemoveOldCopyAsync);

        return administration;
    }

    private static async Task<IResult> StartAsync(
        HttpContext context, Guid id, HomeMoveRequest request, TidholdDbContext database, HomeMoveQueue queue, TimeProvider timeProvider)
    {
        var cancellationToken = context.RequestAborted;
        if (request.LocationId is not { } locationId)
        {
            return TypedResults.Problem("Name the storage location to move the home to.", statusCode: StatusCodes.Status400BadRequest, title: "The move is not valid.");
        }

        if (!await database.Users.AnyAsync(user => user.Id == id, cancellationToken).ConfigureAwait(false)
            || await database.StorageLocations.AsNoTracking().FirstOrDefaultAsync(location => location.Id == locationId, cancellationToken).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.NotFound();
        }

        if (!StorageLocationCatalog.IsAvailable(target))
        {
            return Conflict("The folder of this location cannot be reached.");
        }

        if (await database.UserHomes.AsNoTracking().FirstOrDefaultAsync(home => home.UserId == id, cancellationToken).ConfigureAwait(false) is not { } current)
        {
            return await PlaceNewHomeAsync(database, id, target, timeProvider, cancellationToken).ConfigureAwait(false);
        }

        if (current.LocationId == target.Id)
        {
            return Conflict("The home is already in this location.");
        }

        var move = new HomeMove
        {
            Id = Guid.NewGuid(),
            UserId = id,
            SourceLocationId = current.LocationId,
            SourceFolder = current.Folder,
            TargetLocationId = target.Id,
            State = HomeMoveState.Queued,
            RequestedAt = timeProvider.GetUtcNow(),
        };
        database.HomeMoves.Add(move);
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            return Conflict("A move of this home is already under way.");
        }

        queue.Notify();
        return TypedResults.Accepted($"/api/admin/home-moves/{move.Id}", new HomeMoveCreated(move.Id));
    }

    // A user who never opened their files has no folder yet: the home is simply created in the chosen location.
    private static async Task<IResult> PlaceNewHomeAsync(TidholdDbContext database, Guid userId, StorageLocation target, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        database.UserHomes.Add(new UserHome { UserId = userId, LocationId = target.Id, Folder = FileAccessPolicy.HomeFolderOf(userId), CreatedAt = timeProvider.GetUtcNow() });
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            return Conflict("The user opened their files meanwhile; ask for the move again.");
        }

        return TypedResults.NoContent();
    }

    private static async Task<IResult> ListAsync(HttpContext context, TidholdDbContext database, IOptions<HomeMovesOptions> options)
    {
        var moves = await (
            from move in database.HomeMoves.AsNoTracking()
            join user in database.Users on move.UserId equals user.Id
            join source in database.StorageLocations on move.SourceLocationId equals source.Id
            join target in database.StorageLocations on move.TargetLocationId equals target.Id
            orderby move.RequestedAt descending
            select new { Move = move, user.UserName, Source = source.Name, Target = target.Name })
            .Take(options.Value.MaximumListedMoves)
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);

        return TypedResults.Ok(new HomeMoveList((long)options.Value.ProgressSaveInterval.TotalMilliseconds, moves.Select(entry => new HomeMoveSummary(
            entry.Move.Id,
            entry.Move.UserId,
            entry.UserName,
            entry.Source,
            entry.Target,
            StateName(entry.Move.State),
            entry.Move.BytesTotal,
            entry.Move.BytesCopied,
            entry.Move.Error,
            entry.Move.OldCopyKept,
            entry.Move.RequestedAt,
            entry.Move.FinishedAt))));
    }

    private static async Task<IResult> CancelAsync(HttpContext context, Guid id, TidholdDbContext database, HomeMoveQueue queue, TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        var cancelled = await database.HomeMoves
            .Where(move => move.Id == id && (move.State == HomeMoveState.Queued || move.State == HomeMoveState.Copying))
            .ExecuteUpdateAsync(setters => setters.SetProperty(move => move.State, HomeMoveState.Cancelled).SetProperty(move => move.FinishedAt, now), context.RequestAborted)
            .ConfigureAwait(false);
        if (cancelled == 0)
        {
            return await database.HomeMoves.AnyAsync(move => move.Id == id, context.RequestAborted).ConfigureAwait(false)
                ? Conflict("The move has already switched the home to its new location, or has ended.")
                : TypedResults.NotFound();
        }

        queue.Cancel(id);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> RemoveOldCopyAsync(HttpContext context, Guid id, TidholdDbContext database)
    {
        if (await database.HomeMoves.FirstOrDefaultAsync(move => move.Id == id, context.RequestAborted).ConfigureAwait(false) is not { } move)
        {
            return TypedResults.NotFound();
        }

        var source = await database.StorageLocations.AsNoTracking().FirstAsync(location => location.Id == move.SourceLocationId, context.RequestAborted).ConfigureAwait(false);
        if (move.State != HomeMoveState.Done || !move.OldCopyKept || !StorageLocationCatalog.IsAvailable(source))
        {
            return Conflict("No old copy of this home can be removed: it was never kept, is already removed, or its disk cannot be reached.");
        }

        var aside = HomeMoveExecutor.SetAsidePathOf(move.Id, source);
        var shown = Path.GetRelativePath(source.RootPath, aside);
        if (FileAccessPolicy.HasLinkBelow(source.RootPath, aside))
        {
            return Conflict($"{shown} in {source.Name} is a link or lies below one; Tidhold never creates one. Nothing was deleted: check the folder on the server.");
        }

        try
        {
            if (Directory.Exists(aside))
            {
                Directory.Delete(aside, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Conflict($"The old copy {shown} in {source.Name} could not be removed completely: {exception.Message}");
        }

        move.OldCopyKept = false;
        await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static string StateName(HomeMoveState state) => state switch
    {
        HomeMoveState.Queued => "queued",
        HomeMoveState.Copying => "copying",
        HomeMoveState.Switched => "switched",
        HomeMoveState.Done => "done",
        HomeMoveState.Failed => "failed",
        _ => "cancelled",
    };

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: "The home cannot be moved this way.");
}
