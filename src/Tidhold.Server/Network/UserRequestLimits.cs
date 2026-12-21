using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Network;

/// <summary>
/// Own request limits of the accounts that have one, kept in memory: the rate limiter picks a partition for every request
/// and cannot wait for the database (ADR 0024).
/// </summary>
internal sealed class UserRequestLimits
{
    /// <summary>Highest limit an administrator can give, far above what a browser sends in a window.</summary>
    public const int MaximumPermits = 1_000_000;

    private readonly ConcurrentDictionary<Guid, int> _limits = new();

    public int? Of(Guid userId) => _limits.TryGetValue(userId, out var limit) ? limit : null;

    public void Set(Guid userId, int? limit)
    {
        if (limit is { } own)
        {
            _limits[userId] = own;
        }
        else
        {
            _limits.TryRemove(userId, out _);
        }
    }

    public async Task LoadAsync(TidholdDbContext database, CancellationToken cancellationToken)
    {
        var own = await database.Users.AsNoTracking()
            .Where(user => user.RequestLimit != null)
            .Select(user => new { user.Id, user.RequestLimit })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        _limits.Clear();
        foreach (var entry in own)
        {
            Set(entry.Id, entry.RequestLimit);
        }
    }
}

/// <summary>Loads the own request limits once the database is migrated.</summary>
internal sealed class UserRequestLimitsLoader(IServiceScopeFactory scopes, UserRequestLimits limits) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await limits.LoadAsync(scope.ServiceProvider.GetRequiredService<TidholdDbContext>(), cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
