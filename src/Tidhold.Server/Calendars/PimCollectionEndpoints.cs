using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Api;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>
/// The calendars and address books of the signed-in account, from the Account page (ADR 0045): listed with their addresses,
/// created, renamed, deleted, shared, and filled from an imported file. Only the owner manages a collection. To anyone else it does not exist.
/// </summary>
internal static class PimCollectionEndpoints
{
    public static IEndpointRouteBuilder MapPimCollectionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var collections = endpoints.MapGroup("/api/collections")
            .RequireAuthorization()
            .CookieOnly()
            .WithMetadata(new Accounts.RequestBodyLimit(endpoints.ServiceProvider));
        collections.MapGet(string.Empty, ListAsync);
        collections.MapPost(string.Empty, CreateAsync);
        collections.MapPut("/{id:guid}", ChangeAsync);
        collections.MapDelete("/{id:guid}", DeleteAsync);
        collections.MapPost("/{id:guid}/import", PimImportEndpoints.ImportAsync).WithMetadata(new PimImportEndpoints.PimImportBodyLimit(endpoints.ServiceProvider));
        collections.MapPut("/{id:guid}/grants", PimGrantEndpoints.GrantAsync);
        collections.MapDelete("/{id:guid}/grants/{kind}/{granteeId:guid}", PimGrantEndpoints.RevokeAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        HttpContext context, UserManager<TidholdUser> users, PimCollectionStore store, PimAccessReader access, TidholdDbContext database)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var cancellationToken = context.RequestAborted;
        await store.EnsureDefaultsAsync(userId, cancellationToken).ConfigureAwait(false);
        var owned = await database.PimCollections.AsNoTracking()
            .Where(collection => collection.OwnerId == userId && collection.DeletedAt == null)
            .OrderBy(collection => collection.Kind).ThenBy(collection => collection.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var grants = await PimGrantEndpoints.SummariesAsync(database, [.. owned.Select(collection => collection.Id)], cancellationToken).ConfigureAwait(false);
        var shared = await access.SharedWithAsync(userId, kind: null, cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok(new CollectionList(
            [.. owned.Select(collection => new OwnedCollection(
                collection.Id,
                PimKindText.Of(collection.Kind),
                collection.Name,
                collection.Color,
                PimPaths.CollectionHref(context, collection.Kind, collection.Id),
                grants.TryGetValue(collection.Id, out var given) ? given : []))],
            [.. shared.Select(opened => new SharedCollection(
                opened.Collection.Id,
                PimKindText.Of(opened.Collection.Kind),
                opened.Collection.Name,
                opened.OwnerName,
                ShareRightText.Of(opened.Access),
                PimPaths.CollectionHref(context, opened.Collection.Kind, opened.Collection.Id)))]));
    }

    private static async Task<IResult> CreateAsync(
        HttpContext context, CreateCollectionRequest request, UserManager<TidholdUser> users, PimCollectionStore store, IOptions<CalendarOptions> options)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        if (PimKindText.Parse(request.Kind) is not { } kind)
        {
            return Invalid("The kind must be calendar or addressbook.");
        }

        var name = (request.Name ?? string.Empty).Trim();
        if (!store.IsValidName(name))
        {
            return NameProblem(options.Value);
        }

        await store.EnsureDefaultsAsync(userId, context.RequestAborted).ConfigureAwait(false);
        var created = await store.CreateAsync(userId, kind, name, context.RequestAborted).ConfigureAwait(false);
        if (created is null)
        {
            return TypedResults.Problem(
                $"An account holds at most {options.Value.MaximumCollectionsPerAccount} calendars and address books. Delete one first.",
                statusCode: StatusCodes.Status409Conflict,
                title: "Too many calendars and address books.");
        }

        return TypedResults.Created($"/api/collections/{created.Id}", new CollectionCreated(created.Id, PimPaths.CollectionHref(context, kind, created.Id)));
    }

    private static async Task<IResult> ChangeAsync(
        HttpContext context, Guid id, ChangeCollectionRequest request, UserManager<TidholdUser> users, PimCollectionStore store, IOptions<CalendarOptions> options)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var name = request.Name?.Trim();
        if (name is not null && !store.IsValidName(name))
        {
            return NameProblem(options.Value);
        }

        var color = request.Color?.Trim();
        if (color is { Length: > 0 } && !PimCollectionChange.IsColor(color))
        {
            return Invalid("The color must be written #RRGGBB or #RRGGBBAA.");
        }

        return await store.ChangeAsync(userId, id, name, color, context.RequestAborted).ConfigureAwait(false)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<IResult> DeleteAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, PimCollectionStore store)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        return await store.DeleteAsync(userId, id, context.RequestAborted).ConfigureAwait(false) ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static IResult NameProblem(CalendarOptions options) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["name"] = [$"Give a name of 1 to {options.NameMaximumLength} characters."],
        });

    private static IResult Invalid(string title) => TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);
}
