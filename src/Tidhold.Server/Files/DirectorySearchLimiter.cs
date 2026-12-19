using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Files;

/// <summary>
/// Counts directory searches per signed-in user (ADR 0009). The rate limiting middleware runs before authentication, where
/// the user is not known yet, so the route asks this limiter itself.
/// </summary>
internal sealed class DirectorySearchLimiter(IOptions<SharesOptions> options) : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<Guid, Guid>(userId =>
        RateLimitPartition.GetFixedWindowLimiter(
            userId,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = options.Value.DirectorySearchLimit, Window = options.Value.DirectorySearchWindow, QueueLimit = 0 }));

    /// <summary>Whether <paramref name="userId"/> may search now.</summary>
    public bool TryTake(Guid userId)
    {
        using var lease = _limiter.AttemptAcquire(userId);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
