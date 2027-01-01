using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>A pattern of files or folders that are left out.</summary>
/// <param name="IsFolder">Whether it is about folders rather than files.</param>
/// <param name="Pattern">A name or a path, as the client reads it.</param>
internal sealed record SyncChoiceFilter(bool IsFolder, string Pattern);

/// <summary>What a computer leaves out of a folder.</summary>
/// <param name="Excluded">Paths from that folder.</param>
/// <param name="Filters">Patterns.</param>
internal sealed record SyncChoicesContent(IReadOnlyList<string>? Excluded, IReadOnlyList<SyncChoiceFilter>? Filters);

/// <summary>What a computer writes.</summary>
/// <param name="Computer">Its name, for the user.</param>
/// <param name="IsCommon">Whether it keeps the same choices as the other computers that say so.</param>
/// <param name="Excluded">Paths from the folder.</param>
/// <param name="Filters">Patterns.</param>
/// <param name="ChangedAt">When another computer changed them, if they were taken from it. Null when they were changed there.</param>
internal sealed record SyncChoicesRequest(string? Computer, bool IsCommon, IReadOnlyList<string>? Excluded, IReadOnlyList<SyncChoiceFilter>? Filters, DateTimeOffset? ChangedAt = null);

/// <summary>What a computer of the account leaves out.</summary>
/// <param name="Id">Its link.</param>
/// <param name="Computer">Its name.</param>
/// <param name="IsCommon">Whether it keeps the same choices as the other computers that say so.</param>
/// <param name="ChangedAt">When it last left out something else.</param>
/// <param name="Excluded">Paths from the folder.</param>
/// <param name="Filters">Patterns.</param>
/// <param name="SeenAt">When it last told them, the same or others.</param>
internal sealed record SyncChoicesSummary(Guid Id, string Computer, bool IsCommon, DateTimeOffset ChangedAt, IReadOnlyList<string> Excluded, IReadOnlyList<SyncChoiceFilter> Filters, DateTimeOffset SeenAt);

/// <summary>What the computers of an account leave out of a folder they synchronise (ADR 0080).</summary>
internal static class SyncChoicesEndpoints
{
    /// <summary>The choices of every computer of the account for one folder, the last changed first.</summary>
    public static async Task<IResult> ListAsync(HttpContext context, string? folder, FileRequestResolver resolver, TidholdDbContext database)
    {
        var (grant, relative, failure) = await resolver.ResolveListedAsync(context, folder).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var place = PlaceOf(context, grant, relative);
        var found = await database.SyncChoices.AsNoTracking()
            .Where(choices => choices.UserId == grant.UserId && choices.Place == place)
            .OrderByDescending(choices => choices.ChangedAt)
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        return TypedResults.Ok(found.ConvertAll(Describe));
    }

    /// <summary>Writes the choices of one computer. The same ones again only tell that it still has the link.</summary>
    public static async Task<IResult> WriteAsync(
        HttpContext context, Guid id, string? folder, [FromBody] SyncChoicesRequest request, FileRequestResolver resolver, TidholdDbContext database, IOptions<SyncOptions> options, TimeProvider clock)
    {
        var (grant, relative, failure) = await resolver.ResolveListedAsync(context, folder).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var content = JsonSerializer.Serialize(new SyncChoicesContent(request.Excluded ?? [], request.Filters ?? []));
        if (request.Computer is not { Length: > 0 and <= SyncChoices.MaximumComputerLength } computer || Encoding.UTF8.GetByteCount(content) > options.Value.MaximumChoicesBytes)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "These exclusions are too long, or do not name their computer.");
        }

        var (now, place) = (clock.GetUtcNow(), PlaceOf(context, grant, relative));
        var known = await database.SyncChoices.FirstOrDefaultAsync(choices => choices.UserId == grant.UserId && choices.Id == id, context.RequestAborted).ConfigureAwait(false);
        if (known is null)
        {
            known = new SyncChoices { UserId = grant.UserId, Id = id };
            database.SyncChoices.Add(known);
        }

        // A computer that joins the common list brings its own to it: that is a change for the others.
        var isJoining = request.IsCommon && !known.IsCommon;
        if (isJoining || !string.Equals(known.Content, content, StringComparison.Ordinal) || !string.Equals(known.Place, place, StringComparison.Ordinal))
        {
            (known.Content, known.Place, known.ChangedAt) = (content, place, request.ChangedAt is { } since && since < now ? since : now);
        }

        (known.Computer, known.IsCommon, known.SeenAt) = (computer, request.IsCommon, now);
        try
        {
            await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "The same computer wrote them at the same time.");
        }

        await DropOldAsync(database, grant.UserId, now, options.Value, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(Describe(known));
    }

    /// <summary>Forgets the choices of a computer that no longer has the link.</summary>
    public static async Task<IResult> ForgetAsync(HttpContext context, Guid id, FileRequestResolver resolver, TidholdDbContext database)
    {
        var (grant, _, failure) = await resolver.ResolveListedAsync(context, string.Empty).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        await database.SyncChoices.Where(choices => choices.UserId == grant.UserId && choices.Id == id).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    // The same for a password of the whole home and for one of that folder only.
    private static string PlaceOf(HttpContext context, FileAccessGrant grant, RelativePath relative) =>
        FileRequestResolver.ShareIdOf(context) is { } share ? $"share/{share:N}/{relative.Value}" : $"home/{grant.HomePathOf(relative)}";

    // A computer that is gone for good says nothing, and an account must not fill the database.
    private static async Task DropOldAsync(TidholdDbContext database, Guid userId, DateTimeOffset now, SyncOptions options, CancellationToken cancellationToken)
    {
        var expiry = now.AddDays(-options.ChoicesRetentionDays);
        await database.SyncChoices.Where(choices => choices.SeenAt < expiry).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var extra = await database.SyncChoices.Where(choices => choices.UserId == userId)
            .OrderByDescending(choices => choices.SeenAt)
            .Skip(options.MaximumChoicesPerAccount)
            .Select(choices => choices.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (extra.Count > 0)
        {
            await database.SyncChoices.Where(choices => choices.UserId == userId && extra.Contains(choices.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static SyncChoicesSummary Describe(SyncChoices choices)
    {
        var content = JsonSerializer.Deserialize<SyncChoicesContent>(choices.Content);
        return new SyncChoicesSummary(choices.Id, choices.Computer, choices.IsCommon, choices.ChangedAt, content?.Excluded ?? [], content?.Filters ?? [], choices.SeenAt);
    }
}
