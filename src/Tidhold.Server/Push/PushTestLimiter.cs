using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Push;

/// <summary>
/// Lets each account send one test notification per <see cref="PushOptions.TestInterval"/>. Every test goes to all the
/// account's devices, signed with the server's single key, and push services throttle a key that posts too much.
/// </summary>
internal sealed class PushTestLimiter(IOptions<PushOptions> options) : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<Guid, Guid>(userId =>
        options.Value.TestInterval <= TimeSpan.Zero
            ? RateLimitPartition.GetNoLimiter(userId)
            : RateLimitPartition.GetFixedWindowLimiter(userId, _ => new FixedWindowRateLimiterOptions { PermitLimit = 1, Window = options.Value.TestInterval, QueueLimit = 0 }));

    /// <summary>Whether <paramref name="userId"/> may send a test now.</summary>
    public bool TryTake(Guid userId)
    {
        using var lease = _limiter.AttemptAcquire(userId);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
