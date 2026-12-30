using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>
/// The moments when a lockdown, a recovery or an administrator ended all the sessions of an account at once (ADR 0040). The latest of them is
/// kept in memory, so a session issued after it costs no query, and only an older one is looked up for its account.
/// </summary>
internal sealed class SessionRevocations
{
    private readonly Lock _gate = new();
    private DateTimeOffset? _latest;
    private bool _loaded;

    /// <summary>Notes that the sessions of one account or more were ended at <paramref name="at"/>.</summary>
    public void Record(DateTimeOffset at)
    {
        lock (_gate)
        {
            if (_latest is null || at > _latest)
            {
                _latest = at;
            }
        }
    }

    /// <summary>Whether sessions were ended at <paramref name="at"/> or since, as far as this run of the server knows.</summary>
    public bool AnySince(DateTimeOffset at)
    {
        lock (_gate)
        {
            return _latest >= at;
        }
    }

    /// <summary>Whether the session of <paramref name="userId"/> issued at <paramref name="issuedAt"/> may predate the end of its sessions.</summary>
    public async Task<bool> MayPredateAsync(TidholdDbContext database, Guid userId, DateTimeOffset issuedAt, CancellationToken cancellationToken)
    {
        // The cookie keeps its time to the second only, so a session of the same second may come before or after: it is checked.
        if (await LatestAsync(database, cancellationToken).ConfigureAwait(false) is not { } latest || issuedAt > latest)
        {
            return false;
        }

        var account = await database.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new { user.SessionsRevokedAt })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return account is null || (account.SessionsRevokedAt is { } at && issuedAt <= at);
    }

    private async Task<DateTimeOffset?> LatestAsync(TidholdDbContext database, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_loaded)
            {
                return _latest;
            }
        }

        // A family server holds a few accounts. Reading them all once is simpler than a maximum over a converted column.
        var stored = await database.Users.AsNoTracking()
            .Where(user => user.SessionsRevokedAt != null)
            .Select(user => user.SessionsRevokedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // A deleted account has no row left to say when its sessions ended, while its cookies may still be around.
        var deleted = await database.DeletedAccounts.AsNoTracking().Select(account => account.DeletedAt).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var at in stored.OfType<DateTimeOffset>().Concat(deleted))
        {
            Record(at);
        }

        lock (_gate)
        {
            _loaded = true;
            return _latest;
        }
    }
}
