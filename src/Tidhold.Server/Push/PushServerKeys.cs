using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Push;

/// <summary>
/// The server's VAPID key pair, made at the first need and kept in the database with its private half protected by Data
/// Protection (ADR 0022). Browsers bind a subscription to the public half, so it must never change once handed out.
/// </summary>
internal sealed class PushServerKeys(IServiceScopeFactory scopes, IDataProtectionProvider protection, TimeProvider clock) : IDisposable
{
    private readonly IDataProtector _protector = protection.CreateProtector("Tidhold.Push.ServerKey");
    private readonly SemaphoreSlim _lock = new(1, 1);
    private ECDsa? _key;

    public async Task<ECDsa> GetAsync(CancellationToken cancellationToken)
    {
        if (_key is { } known)
        {
            return known;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _key ??= await LoadOrCreateAsync(cancellationToken).ConfigureAwait(false);
            return _key;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        _key?.Dispose();
        _lock.Dispose();
    }

    private async Task<ECDsa> LoadOrCreateAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var stored = await database.PushServerKeys.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (stored is not null)
            {
                return Import(stored.ProtectedPrivateKey);
            }

            var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var row = new PushServerKey { ProtectedPrivateKey = _protector.Protect(Convert.ToBase64String(key.ExportPkcs8PrivateKey())), CreatedAt = clock.GetUtcNow() };
            database.PushServerKeys.Add(row);
            try
            {
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return key;
            }
            catch (DbUpdateException)
            {
                // Another process of the same server, such as tidholdctl, wrote its key first. Its key is the one browsers will
                // get, so this one is dropped.
                key.Dispose();
                database.ChangeTracker.Clear();
                var winner = await database.PushServerKeys.AsNoTracking().FirstAsync(cancellationToken).ConfigureAwait(false);
                return Import(winner.ProtectedPrivateKey);
            }
        }
    }

    private ECDsa Import(string protectedKey)
    {
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(_protector.Unprotect(protectedKey)), out _);
        return key;
    }
}
