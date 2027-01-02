using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Sync;

/// <summary>What a computer writes.</summary>
/// <param name="Name">Its name, for the user.</param>
/// <param name="Content">Its folders and settings, a JSON object as the client reads it.</param>
internal sealed record SyncComputerRequest(string? Name, JsonElement Content);

/// <summary>A computer of the account.</summary>
/// <param name="Id">Its number.</param>
/// <param name="Name">Its name.</param>
/// <param name="ChangedAt">When its folders or settings last changed.</param>
/// <param name="SeenAt">When it last told them, the same or others.</param>
/// <param name="Content">Its folders and settings.</param>
internal sealed record SyncComputerSummary(Guid Id, string Name, DateTimeOffset ChangedAt, DateTimeOffset SeenAt, JsonElement Content);

/// <summary>The folders and settings of the computers of an account (ADR 0082).</summary>
internal static class SyncComputerEndpoints
{
    /// <summary>The computers of the account, the last seen first.</summary>
    public static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.NotFound();
        }

        var found = await database.SyncComputers.AsNoTracking()
            .Where(computer => computer.UserId == userId)
            .OrderByDescending(computer => computer.SeenAt)
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        return TypedResults.Ok(found.ConvertAll(computer =>
            new SyncComputerSummary(computer.Id, computer.Name, computer.ChangedAt, computer.SeenAt, JsonSerializer.Deserialize<JsonElement>(computer.Content))));
    }

    /// <summary>Writes the folders and settings of one computer. The same ones again only tell that it is still there.</summary>
    public static async Task<IResult> WriteAsync(
        HttpContext context, Guid id, [FromBody] SyncComputerRequest request, UserManager<TidholdUser> users, TidholdDbContext database, IOptions<SyncOptions> options, TimeProvider clock)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.NotFound();
        }

        if (request.Content.ValueKind != JsonValueKind.Object || request.Name is not { Length: > 0 and <= SyncComputer.MaximumNameLength } name)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "These settings are not an object, or do not name their computer.");
        }

        var content = JsonSerializer.Serialize(request.Content);
        if (Encoding.UTF8.GetByteCount(content) > options.Value.MaximumComputerBytes)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "These settings are too long.");
        }

        var now = clock.GetUtcNow();
        var known = await database.SyncComputers.FirstOrDefaultAsync(computer => computer.UserId == userId && computer.Id == id, context.RequestAborted).ConfigureAwait(false);
        if (known is null)
        {
            known = new SyncComputer { UserId = userId, Id = id };
            database.SyncComputers.Add(known);
        }

        if (!string.Equals(known.Content, content, StringComparison.Ordinal))
        {
            (known.Content, known.ChangedAt) = (content, now);
        }

        (known.Name, known.SeenAt) = (name, now);
        try
        {
            await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "The same computer wrote them at the same time.");
        }

        await DropOldAsync(database, userId, now, options.Value, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>Forgets a computer. Nothing changes on it.</summary>
    public static async Task<IResult> ForgetAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, TidholdDbContext database)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.NotFound();
        }

        await database.SyncComputers.Where(computer => computer.UserId == userId && computer.Id == id).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    // A computer that is gone for good says nothing, and an account must not fill the database.
    private static async Task DropOldAsync(TidholdDbContext database, Guid userId, DateTimeOffset now, SyncOptions options, CancellationToken cancellationToken)
    {
        var expiry = now.AddDays(-options.ChoicesRetentionDays);
        await database.SyncComputers.Where(computer => computer.SeenAt < expiry).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        var extra = await database.SyncComputers.Where(computer => computer.UserId == userId)
            .OrderByDescending(computer => computer.SeenAt)
            .Skip(options.MaximumComputersPerAccount)
            .Select(computer => computer.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (extra.Count > 0)
        {
            await database.SyncComputers.Where(computer => computer.UserId == userId && extra.Contains(computer.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
