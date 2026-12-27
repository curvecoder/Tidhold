using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Blocking;

/// <summary>The block list as an administrator manages it: list, add, remove.</summary>
internal static class BlockListEndpoints
{
    // Matches the database column. A reason is a short note for the administrators, not a setting.
    private const int ReasonMaximumLength = 256;

    public static RouteGroupBuilder MapBlockListEndpoints(this RouteGroupBuilder administration)
    {
        var blocked = administration.MapGroup("/blocked-networks");
        blocked.MapGet(string.Empty, ListAsync);
        blocked.MapPost(string.Empty, AddAsync);
        blocked.MapDelete("/{id:guid}", RemoveAsync);

        return administration;
    }

    private static async Task<IResult> ListAsync(HttpContext context, TidholdDbContext database, TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        var entries = await database.BlockedNetworks.AsNoTracking()
            .Where(entry => entry.ExpiresAt == null || entry.ExpiresAt > now)
            .OrderBy(entry => entry.CreatedAt)
            .Select(entry => new BlockedNetworkSummary(entry.Id, entry.Network, entry.Reason, entry.CreatedAt, entry.ExpiresAt, entry.IsAutomatic, entry.Lockouts, entry.LockoutWindow))
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        return TypedResults.Ok(entries);
    }

    private static async Task<IResult> AddAsync(
        HttpContext context,
        BlockNetworkRequest request,
        TidholdDbContext database,
        BlockList blockList,
        TimeProvider timeProvider,
        IOptions<BlockListOptions> options,
        ProtectedNetworks protectedNetworks)
    {
        if (Validate(request, options.Value.MaximumDuration) is { } invalid)
        {
            return invalid;
        }

        var network = BlockedRange.Parse(request.Network) ?? default;
        if (ProtectedAddressInside(network, context.Connection.RemoteIpAddress, protectedNetworks) is { } protectedAddress)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: $"This network contains {protectedAddress}.");
        }

        // As for an automatic ban, the transaction starts with BEGIN IMMEDIATE: two entries added at once cannot both take the
        // last room.
        var transaction = await database.Database.BeginTransactionAsync(context.RequestAborted).ConfigureAwait(false);
        await using var _ = transaction.ConfigureAwait(false);

        // Expired rows are removed here so that they neither count against the limit nor stay invisible in the list.
        var now = timeProvider.GetUtcNow();
        await database.BlockedNetworks.Where(entry => entry.ExpiresAt != null && entry.ExpiresAt <= now)
            .ExecuteDeleteAsync(context.RequestAborted)
            .ConfigureAwait(false);
        if (await database.BlockedNetworks.CountAsync(context.RequestAborted).ConfigureAwait(false) >= options.Value.MaximumEntries)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "The block list is full. Remove entries or raise Tidhold:BlockList:MaximumEntries.");
        }

        var entry = new BlockedNetwork
        {
            Id = Guid.NewGuid(),
            Network = network.ToString(),
            Reason = request.Reason.Trim(),
            CreatedAt = now,
            ExpiresAt = request.Duration is { } duration ? now + duration : null,
        };
        database.BlockedNetworks.Add(entry);
        await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        await transaction.CommitAsync(context.RequestAborted).ConfigureAwait(false);
        blockList.Invalidate();

        return TypedResults.Created(
            $"/api/admin/blocked-networks/{entry.Id}",
            new BlockedNetworkSummary(entry.Id, entry.Network, entry.Reason, entry.CreatedAt, entry.ExpiresAt, Automatic: false, Lockouts: null, LockoutWindow: null));
    }

    private static async Task<IResult> RemoveAsync(HttpContext context, Guid id, TidholdDbContext database, BlockList blockList)
    {
        var removed = await database.BlockedNetworks.Where(entry => entry.Id == id).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        blockList.Invalidate();
        return removed == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    // Blocking the administrator's own address would lock them out of the screen that lifts the block.
    private static string? ProtectedAddressInside(IPNetwork network, IPAddress? own, ProtectedNetworks protectedNetworks) =>
        own is not null && network.Contains(BlockedRange.Normalize(own)) ? "your own address" : protectedNetworks.ProtectedPartOf(network);

    private static IResult? Validate(BlockNetworkRequest request, TimeSpan maximumDuration)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (request.Network.Length > ReasonMaximumLength || BlockedRange.Parse(request.Network) is null)
        {
            errors["network"] = ["Enter a network such as 203.0.113.0/24, or a single address."];
        }

        if (request.Reason.Length > ReasonMaximumLength)
        {
            errors["reason"] = [$"A reason has at most {ReasonMaximumLength} characters."];
        }

        if (request.Duration is { } duration && (duration <= TimeSpan.Zero || duration > maximumDuration))
        {
            errors["duration"] = [$"A duration must be positive and at most {maximumDuration}. Leave it empty for a block without end."];
        }

        return errors.Count == 0 ? null : TypedResults.ValidationProblem(errors);
    }
}
