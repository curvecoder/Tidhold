using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Api;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>A protected folder, as its owner sees it.</summary>
/// <param name="Path">Path in the owner's home.</param>
/// <param name="UnlockedUntil">Until when its files can be changed, or null while it is locked.</param>
internal sealed record ProtectedFolderSummary(Guid Id, string Path, DateTimeOffset CreatedAt, DateTimeOffset? UnlockedUntil);

/// <summary>The protected folders of the caller.</summary>
/// <param name="UnlockSeconds">How long an unlock lasts.</param>
internal sealed record ProtectedFolderList(IReadOnlyList<ProtectedFolderSummary> Folders, int UnlockSeconds);

/// <summary>The folder to protect.</summary>
internal sealed record ProtectFolderRequest(string? Path);

/// <summary>Protecting a folder and unlocking it, from the site only (ADR 0076).</summary>
internal static class ProtectedFolderEndpoints
{
    private const string Route = "/api/protected-folders";

    public static void MapProtectedFolders(this IEndpointRouteBuilder endpoints)
    {
        var folders = endpoints.MapGroup(Route).RequireAuthorization().WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider)).CookieOnly();
        folders.MapGet(string.Empty, ListAsync);
        folders.MapPost(string.Empty, ProtectAsync);
        folders.MapPost("/passkey-options", (HttpContext context, ReauthenticationService reauthentication) => reauthentication.PasskeyOptionsAsync(context));
        folders.MapPost("/{id:guid}/unlock", UnlockAsync);
        folders.MapPost("/{id:guid}/lock", LockAsync);
        folders.MapDelete("/{id:guid}", RemoveAsync);
    }

    private static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database, IOptions<ProtectedFoldersOptions> options, TimeProvider clock)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var now = clock.GetUtcNow();
        var folders = await database.ProtectedFolders.AsNoTracking().Where(folder => folder.OwnerId == userId).OrderBy(folder => folder.Path).ToListAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(new ProtectedFolderList([.. folders.Select(folder => Describe(folder, now))], (int)options.Value.UnlockDuration.TotalSeconds));
    }

    private static async Task<IResult> ProtectAsync(
        HttpContext context, ProtectFolderRequest request, FileRequestResolver resolver, HomePathFollower follower, TidholdDbContext database, IOptions<ProtectedFoldersOptions> options, TimeProvider clock)
    {
        if (context.Request.Query.ContainsKey("share"))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Only a folder of your home can be protected.");
        }

        var (grant, relative, failure) = await resolver.ResolveAsync(context, request.Path, SpaceAccess.Owner).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        // Held, so that no move takes the folder away between the check and the record.
        using var held = await follower.HoldAsync(grant.OwnerId, context.RequestAborted).ConfigureAwait(false);
        if (relative.IsRoot)
        {
            return Conflict("Protect a folder of your home, not the whole home.");
        }

        if (!Directory.Exists(grant.FullPath))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This folder does not exist.");
        }

        if (DiskNames.RealPathOf(grant.RootPath, relative.Value) is not { } path)
        {
            return Conflict("Use the name the disk gives this folder.");
        }

        var known = await database.ProtectedFolders.Where(folder => folder.OwnerId == grant.OwnerId).ToListAsync(context.RequestAborted).ConfigureAwait(false);
        if (known.Find(folder => HomePathFollower.IsAtOrBelow(path, folder.Path)) is { } above)
        {
            return Conflict($"The folder {above.Path} is protected already, with all it holds.");
        }

        var below = known.Where(folder => HomePathFollower.IsAtOrBelow(folder.Path, path)).ToList();
        if (known.Count - below.Count >= options.Value.MaximumPerAccount)
        {
            return Conflict($"An account protects at most {options.Value.MaximumPerAccount} folders.");
        }

        var now = clock.GetUtcNow();
        var created = new ProtectedFolder { Id = Guid.NewGuid(), OwnerId = grant.OwnerId, Path = path, CreatedAt = now };
        database.ProtectedFolders.RemoveRange(below);
        database.ProtectedFolders.Add(created);
        await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Created($"{Route}/{created.Id}", Describe(created, now));
    }

    private static async Task<IResult> UnlockAsync(
        HttpContext context,
        Guid id,
        ReauthenticationRequest request,
        UserManager<TidholdUser> users,
        AccountInputLimits limits,
        ReauthenticationService reauthentication,
        TidholdDbContext database,
        IOptions<ProtectedFoldersOptions> options,
        TimeProvider clock)
    {
        if (await FindAsync(context, id, users, database).ConfigureAwait(false) is not { } folder)
        {
            return NotFound();
        }

        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        if (await reauthentication.VerifyAsync(context, request).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        var now = clock.GetUtcNow();
        folder.UnlockedUntil = now + options.Value.UnlockDuration;
        return await SaveAsync(context, database, folder, now).ConfigureAwait(false);
    }

    private static async Task<IResult> LockAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, HomePathFollower follower, TidholdDbContext database, TimeProvider clock)
    {
        // A change that was accepted before ends first: once the folder is said to be locked, nothing in it moves.
        using var held = await HoldAsync(context, users, follower).ConfigureAwait(false);
        if (await FindAsync(context, id, users, database).ConfigureAwait(false) is not { } folder)
        {
            return NotFound();
        }

        folder.UnlockedUntil = null;
        return await SaveAsync(context, database, folder, clock.GetUtcNow()).ConfigureAwait(false);
    }

    private static async Task<IResult> RemoveAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, HomePathFollower follower, TidholdDbContext database, TimeProvider clock)
    {
        using var held = await HoldAsync(context, users, follower).ConfigureAwait(false);
        if (await FindAsync(context, id, users, database).ConfigureAwait(false) is not { } folder)
        {
            return NotFound();
        }

        // Otherwise a session left open would be enough to undo the protection.
        if (folder.IsLockedAt(clock.GetUtcNow()))
        {
            return FolderProtection.Refusal();
        }

        await database.ProtectedFolders.Where(entry => entry.Id == id).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<IDisposable?> HoldAsync(HttpContext context, UserManager<TidholdUser> users, HomePathFollower follower) =>
        Guid.TryParse(users.GetUserId(context.User), out var userId) ? await follower.HoldAsync(userId, context.RequestAborted).ConfigureAwait(false) : null;

    private static async Task<ProtectedFolder?> FindAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, TidholdDbContext database) =>
        Guid.TryParse(users.GetUserId(context.User), out var userId)
            ? await database.ProtectedFolders.FirstOrDefaultAsync(folder => folder.Id == id && folder.OwnerId == userId, context.RequestAborted).ConfigureAwait(false)
            : null;

    private static async Task<IResult> SaveAsync(HttpContext context, TidholdDbContext database, ProtectedFolder folder, DateTimeOffset now)
    {
        try
        {
            await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The protection was removed meanwhile, in another window.
            return NotFound();
        }

        return TypedResults.Ok(Describe(folder, now));
    }

    private static ProtectedFolderSummary Describe(ProtectedFolder folder, DateTimeOffset now) =>
        new(folder.Id, folder.Path, folder.CreatedAt, folder.IsLockedAt(now) ? null : folder.UnlockedUntil);

    private static ProblemHttpResult NotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This folder is not protected.");

    private static ProblemHttpResult Conflict(string detail) => TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: "This folder cannot be protected.");
}
