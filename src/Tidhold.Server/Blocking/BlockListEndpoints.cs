using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Network;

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
            .Select(entry => new BlockedNetworkSummary(entry.Id, entry.Network, entry.Reason, entry.CreatedAt, entry.ExpiresAt))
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
        IOptions<ReverseProxyOptions> reverseProxy)
    {
        if (Validate(request, options.Value.MaximumDuration) is { } invalid)
        {
            return invalid;
        }

        var network = BlockedRange.Parse(request.Network) ?? default;
        if (ProtectedAddressInside(network, context.Connection.RemoteIpAddress, reverseProxy.Value) is { } protectedAddress)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: $"This network contains {protectedAddress}.");
        }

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
        blockList.Invalidate();

        return TypedResults.Created(
            $"/api/admin/blocked-networks/{entry.Id}",
            new BlockedNetworkSummary(entry.Id, entry.Network, entry.Reason, entry.CreatedAt, entry.ExpiresAt));
    }

    private static async Task<IResult> RemoveAsync(HttpContext context, Guid id, TidholdDbContext database, BlockList blockList)
    {
        var removed = await database.BlockedNetworks.Where(entry => entry.Id == id).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        blockList.Invalidate();
        return removed == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    // Blocking the administrator's own address would lock them out of the screen that lifts the block. Blocking the proxy
    // or the loopback would refuse every request that reaches the server without a forwarded address, health probes included.
    private static string? ProtectedAddressInside(IPNetwork network, IPAddress? own, ReverseProxyOptions reverseProxy)
    {
        if (own is not null && network.Contains(BlockedRange.Normalize(own)))
        {
            return "your own address";
        }

        if (network.Contains(IPAddress.Loopback) || network.Contains(IPAddress.IPv6Loopback))
        {
            return "the loopback address";
        }

        var proxies = reverseProxy.KnownProxies.Select(BlockedRange.Parse).Concat(reverseProxy.KnownNetworks.Select(BlockedRange.Parse));
        return proxies.Any(proxy => proxy is { } known && BlockedRange.Overlaps(network, known)) ? "a declared proxy" : null;
    }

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
