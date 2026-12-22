using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Counts the account hashes still written by Identity's former PBKDF2 hasher (ADR 0043). The count only goes down, as
/// each such hash is replaced at its owner's next sign-in or password change, so a reading that is too old errs on the
/// side of more decoy work, never of less. Only the start of each hash is looked at, never the hash itself.
/// </summary>
internal sealed class StoredHashCensus(IServiceScopeFactory scopeFactory, IOptions<PasswordStorageOptions> options, TimeProvider clock) : IStoredHashCensus, IDisposable
{
    // PHC strings start with '$'. Identity's own formats are base64 text, which never does.
    private const string PhcStart = "$";

    private readonly SemaphoreSlim _reading = new(1, 1);
    private Reading? _last;

    public async Task<StoredHashCounts> ReadAsync(CancellationToken cancellationToken)
    {
        if (Fresh() is { } counts)
        {
            return counts;
        }

        await _reading.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The reading made while this call waited is the one to use.
            return Fresh() ?? await ReadFromAccountsAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _reading.Release();
        }
    }

    public void Dispose() => _reading.Dispose();

    private StoredHashCounts? Fresh() =>
        Volatile.Read(ref _last) is { } last && clock.GetUtcNow() - last.At < options.Value.LegacyHashCheckInterval ? last.Counts : null;

    private async Task<StoredHashCounts> ReadFromAccountsAsync(CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var total = await database.Users.CountAsync(user => user.PasswordHash != null, cancellationToken).ConfigureAwait(false);
            var legacy = await database.Users
                .CountAsync(user => user.PasswordHash != null && !user.PasswordHash.StartsWith(PhcStart), cancellationToken)
                .ConfigureAwait(false);
            var counts = new StoredHashCounts(legacy, total);
            Volatile.Write(ref _last, new Reading(clock.GetUtcNow(), counts));
            return counts;
        }
    }

    private sealed record Reading(DateTimeOffset At, StoredHashCounts Counts);
}
