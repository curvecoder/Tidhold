using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>What the signed-in user's files take and the limit that applies (ADR 0021).</summary>
internal static class StorageQuotaEndpoints
{
    public static async Task<IResult> GetOwnAsync(HttpContext context, UserManager<TidholdUser> users, StorageQuotaService quotas)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var used = await quotas.UsageOfAsync(userId, context.RequestAborted).ConfigureAwait(false);
        var limit = await quotas.LimitOfAsync(userId, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(new StorageUsage(used, limit));
    }
}

/// <summary>Bytes an account uses, home and trash together, and its limit, null when it has none.</summary>
internal sealed record StorageUsage(long UsedBytes, long? LimitBytes);
