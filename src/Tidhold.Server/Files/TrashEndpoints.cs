using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Api;
using Tidhold.Server.Calendars;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>An entry of the trash: a file, a folder, a calendar or an address book.</summary>
/// <param name="Id">Identifier used to restore or delete it.</param>
/// <param name="Name">Name it had.</param>
/// <param name="Path">Path it had in the home, or null for a calendar or an address book.</param>
/// <param name="IsFolder">Whether it is a folder.</param>
/// <param name="Size">Bytes of the file, of all files of the folder, or of all objects of the calendar or address book.</param>
/// <param name="DeletedBy">User name of who deleted it.</param>
/// <param name="DeletedAt">When it was deleted.</param>
/// <param name="ExpiresAt">When it is deleted for good.</param>
/// <param name="Kind"><c>file</c>, <c>folder</c>, <c>calendar</c> or <c>addressbook</c>.</param>
/// <param name="Count">Events and tasks of a calendar, or contacts of an address book. Null for a file or a folder.</param>
internal sealed record TrashEntry(
    Guid Id, string Name, string? Path, bool IsFolder, long Size, string DeletedBy, DateTimeOffset DeletedAt, DateTimeOffset ExpiresAt, string Kind, int? Count);

/// <summary>The user's trash, newest first.</summary>
/// <param name="RetentionDays">Days an entry stays before it is deleted for good.</param>
/// <param name="Items">Its entries, or those the filter found.</param>
/// <param name="Truncated">Whether there are more, older, that are not listed.</param>
internal sealed record TrashListing(int RetentionDays, IReadOnlyList<TrashEntry> Items, bool Truncated);

/// <summary>Where a restored entry now is.</summary>
/// <param name="Path">Its path in the home, with a number added when its name was taken, or null for a calendar or an address book.</param>
/// <param name="Kind"><c>file</c>, <c>folder</c>, <c>calendar</c> or <c>addressbook</c>.</param>
/// <param name="Name">Its name now, with a number added when its name was taken.</param>
internal sealed record RestoredEntry(string? Path, string Kind, string Name);

/// <summary>The words the trash uses for the kinds of its entries.</summary>
internal static class TrashKind
{
    public const string File = "file";

    public const string Folder = "folder";

    public static string Of(TrashItem item) => item.IsFolder ? Folder : File;
}

/// <summary>
/// Routes of the trash: list, restore, delete for good and empty (ADR 0019). Calendars and address books share it with the
/// files (ADR 0048).
/// </summary>
internal static partial class TrashEndpoints
{
    private const string LogCategory = "Tidhold.Server.Files.Trash";

    public static IEndpointRouteBuilder MapTidholdTrash(this IEndpointRouteBuilder endpoints)
    {
        var trash = endpoints.MapGroup("/api/trash").RequireAuthorization().CookieOnly();
        trash.MapGet(string.Empty, ListAsync);
        trash.MapPost("/{id:guid}/restore", RestoreAsync);
        trash.MapDelete("/{id:guid}", DeleteAsync);
        trash.MapDelete(string.Empty, EmptyAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        HttpContext context,
        string? filter,
        UserManager<TidholdUser> users,
        TrashStore trash,
        PimCollectionTrash collections,
        SearchSlots slots,
        IOptions<TrashOptions> options)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var settings = options.Value;
        var cancellationToken = context.RequestAborted;
        var text = filter?.Trim() ?? string.Empty;
        var limits = context.RequestServices.GetRequiredService<IOptions<SearchOptions>>().Value;
        if (text.Length > limits.MaximumQueryLength)
        {
            return TypedResults.Problem($"Type at most {limits.MaximumQueryLength} characters.", statusCode: StatusCodes.Status400BadRequest, title: "The filter is too long.");
        }

        // A filter reads the whole trash: it counts among the searches one account runs at once.
        var search = text.Length == 0 ? null : new NameSearch(text);
        using var slot = search is null ? null : slots.TryTake(userId, limits.MaximumConcurrentPerUser);
        if (search is not null && slot is null)
        {
            return FileSearchEndpoints.TooManyAtOnce(limits);
        }

        // One more than the limit, to know whether there are others.
        var items = await trash.ListAsync(userId, search, settings.MaximumListedItems + 1, cancellationToken).ConfigureAwait(false);
        var trashed = await collections.ListAsync(userId, search, settings.MaximumListedItems + 1, cancellationToken).ConfigureAwait(false);

        // Only the owner deletes a calendar or an address book, so the owner's name is the one of who deleted it.
        var ownerName = trashed.Count == 0 ? string.Empty : users.GetUserName(context.User) ?? string.Empty;
        var files = items.Select(item => new TrashEntry(
            item.Id, item.Name, item.Path, item.IsFolder, item.Size, item.DeletedBy, item.DeletedAt, item.DeletedAt.AddDays(settings.RetentionDays), TrashKind.Of(item), null));
        var calendars = trashed.Select(collection => new TrashEntry(
            collection.Id,
            collection.Name,
            null,
            false,
            collection.Size,
            ownerName,
            collection.DeletedAt,
            collection.DeletedAt.AddDays(settings.RetentionDays),
            PimKindText.Of(collection.Kind),
            collection.Count));
        return TypedResults.Ok(new TrashListing(
            settings.RetentionDays,
            [.. files.Concat(calendars).OrderByDescending(entry => entry.DeletedAt).Take(settings.MaximumListedItems)],
            items.Count + trashed.Count > settings.MaximumListedItems));
    }

    private static async Task<IResult> RestoreAsync(
        HttpContext context,
        Guid id,
        UserManager<TidholdUser> users,
        TrashStore trash,
        PimCollectionTrash collections,
        IOptions<CalendarOptions> calendarOptions,
        FileRequestResolver resolver,
        HomePathFollower follower,
        ILoggerFactory loggers)
    {
        // An entry goes back to its owner's home only, the place it was deleted from. A share named in the address would send it elsewhere.
        if (context.Request.Query.ContainsKey("share"))
        {
            return TypedResults.Problem(
                "A trash entry goes back to its owner's files. Remove the share parameter.", statusCode: StatusCodes.Status400BadRequest, title: "The share parameter is not accepted here.");
        }

        if (await FindAsync(context, id, users, trash).ConfigureAwait(false) is not { } item)
        {
            return await RestoreCollectionAsync(context, id, users, collections, calendarOptions.Value).ConfigureAwait(false);
        }

        // Resolved in the user's own home, the owner's: the write rules and a running move of the home apply as to any write.
        var parentPath = item.Path.Contains('/', StringComparison.Ordinal) ? item.Path[..item.Path.LastIndexOf('/')] : string.Empty;
        var (grant, _, failure) = await resolver.ResolveAsync(context, parentPath, SpaceAccess.Write).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? NotFound();
        }

        try
        {
            var restore = await trash.RestoreAsync(item, grant, follower, context.RequestAborted).ConfigureAwait(false);
            return restore switch
            {
                { Path: { } path } => TypedResults.Ok(new RestoredEntry(path, TrashKind.Of(item), path[(path.LastIndexOf('/') + 1)..])),
                { Failure: TrashRestoreFailure.FilesGone } => TypedResults.Problem(
                    "Its files are no longer on the disk. It was removed from the trash.", statusCode: StatusCodes.Status404NotFound, title: "This item cannot be restored."),
                { Failure: TrashRestoreFailure.ParentIsAFile } => Conflict("A file now has the name of a folder of its path: rename that file, then restore again."),
                { Failure: TrashRestoreFailure.NameUnavailable } => Conflict("No free name is left for it in its folder: rename or move the entries there, then restore again."),
                _ => Unavailable(),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or HomeMoveException)
        {
            loggers.CreateLogger(LogCategory).LogWarning(exception, "Restoring trash entry {Id} failed", item.Id);
            return Conflict("The file system refused the restore. The item stays in the trash. A file may be open in another program.");
        }
    }

    private static async Task<IResult> RestoreCollectionAsync(
        HttpContext context, Guid id, UserManager<TidholdUser> users, PimCollectionTrash collections, CalendarOptions options)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return NotFound();
        }

        return await collections.RestoreAsync(userId, id, context.RequestAborted).ConfigureAwait(false) switch
        {
            null => NotFound(),
            { Name: { } name, Kind: var kind } => TypedResults.Ok(new RestoredEntry(null, PimKindText.Of(kind), name)),
            { Failure: PimRestoreFailure.TooManyCollections } => Conflict(
                $"An account holds at most {options.MaximumCollectionsPerAccount} calendars and address books. Delete one first."),
            _ => Conflict("No free name is left for it: rename the calendars or address books that take its name, then restore again."),
        };
    }

    private static async Task<IResult> DeleteAsync(
        HttpContext context, Guid id, UserManager<TidholdUser> users, TrashStore trash, PimCollectionTrash collections, ILoggerFactory loggers)
    {
        if (await FindAsync(context, id, users, trash).ConfigureAwait(false) is not { } item)
        {
            return Guid.TryParse(users.GetUserId(context.User), out var userId)
                && await collections.DeleteForeverAsync(userId, id, context.RequestAborted).ConfigureAwait(false)
                    ? TypedResults.NoContent()
                    : NotFound();
        }

        return await DeleteForeverAsync([item], trash, loggers, context.RequestAborted).ConfigureAwait(false);
    }

    private static async Task<IResult> EmptyAsync(
        HttpContext context, UserManager<TidholdUser> users, TrashStore trash, PimCollectionTrash collections, IOptions<TrashOptions> options, ILoggerFactory loggers)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        // Taken in batches of the listing size, so that a large trash is emptied without loading all of it at once.
        while (await trash.ListAsync(userId, search: null, options.Value.MaximumListedItems, context.RequestAborted).ConfigureAwait(false) is { Count: > 0 } items)
        {
            var result = await DeleteForeverAsync(items, trash, loggers, context.RequestAborted).ConfigureAwait(false);
            if (result is not NoContent)
            {
                return result;
            }
        }

        await collections.DeleteAllAsync(userId, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteForeverAsync(IEnumerable<TrashItem> items, TrashStore trash, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            try
            {
                if (!await trash.DeleteForeverAsync(item, cancellationToken).ConfigureAwait(false))
                {
                    return Unavailable();
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                loggers.CreateLogger(LogCategory).LogWarning(exception, "Deleting trash entry {Id} failed", item.Id);
                return Conflict("A file could not be deleted. The item stays in the trash. A file may be open in another program.");
            }
        }

        return TypedResults.NoContent();
    }

    private static async Task<TrashItem?> FindAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, TrashStore trash) =>
        Guid.TryParse(users.GetUserId(context.User), out var userId)
            ? await trash.FindAsync(userId, id, context.RequestAborted).ConfigureAwait(false)
            : null;

    private static IResult NotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This item is not in your trash.");

    private static IResult Unavailable() =>
        TypedResults.Problem(
            "The disk that holds this item cannot be reached. The administrator has been told by the health checks.",
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "This item is unavailable.");

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: "This change cannot be made.");
}
