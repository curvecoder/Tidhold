using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;

namespace Tidhold.Server.Dav;

/// <summary>The app passwords of the accounts: created, listed, revoked and checked.</summary>
internal sealed class AppPasswordStore(TidholdDbContext database, UserManager<TidholdUser> users, LockdownState lockdown, IOptions<DavOptions> options, TimeProvider time)
{
    public async Task<List<AppPasswordView>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var stored = await database.AppPasswords
            .Where(password => password.UserId == userId)
            .Select(password => new { password.Id, password.Name, password.CreatedAt, password.LastUsedAt, password.Folder, password.FolderDetached, password.Scope })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. stored.Select(password => new AppPasswordView(
                password.Id, password.Name, password.CreatedAt, password.LastUsedAt, password.Folder, password.FolderDetached, AppPasswordScopes.Text(password.Scope))),
        ];
    }

    public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        database.AppPasswords.CountAsync(password => password.UserId == userId, cancellationToken);

    /// <summary>
    /// Stores a new password, limited to <paramref name="folder"/> when one is given, and returns it in clear, the only time it
    /// is seen.
    /// </summary>
    public async Task<CreatedAppPassword> CreateAsync(Guid userId, string name, string? folder, AppPasswordScope scope, CancellationToken cancellationToken)
    {
        var secret = AppPasswordSecret.Create();
        var password = new AppPassword
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = name,
            SecretHash = AppPasswordSecret.Hash(secret),
            CreatedAt = time.GetUtcNow(),
            Folder = folder,
            Scope = scope,
        };
        database.AppPasswords.Add(password);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CreatedAppPassword(password.Id, password.Name, secret, password.CreatedAt, password.Folder, AppPasswordScopes.Text(scope));
    }

    public async Task<bool> RevokeAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        await database.AppPasswords.Where(password => password.Id == id && password.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0;

    /// <summary>Revokes every app password of <paramref name="userId"/>.</summary>
    public Task<int> RevokeAllAsync(Guid userId, CancellationToken cancellationToken) =>
        database.AppPasswords.Where(password => password.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>The account this user name and app password open, with the folder it is limited to, or null. A disabled account opens nothing.</summary>
    public async Task<VerifiedAppPassword?> VerifyAsync(string userName, string password, CancellationToken cancellationToken)
    {
        var hash = AppPasswordSecret.Hash(password);
        var user = await users.FindByNameAsync(userName).ConfigureAwait(false);

        // The hashes are read even for an unknown or disabled account, so the answer takes as long and does not tell
        // which user names exist. Identity's lockout is not checked: it stops password guessing, which an app password
        // of 160 random bits does not need, and the failures still count against the address.
        var owner = user is { IsDisabled: false } ? user.Id : Guid.Empty;
        var stored = await database.AppPasswords
            .Where(candidate => candidate.UserId == owner)
            .Select(candidate => new { candidate.Id, candidate.SecretHash, candidate.LastUsedAt, candidate.Folder, candidate.FolderDetached, candidate.Scope })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Every hash is compared, in fixed time, so the answer time tells nothing about which one came close.
        var match = stored.Aggregate(
            (Matched: (Guid?)null, Last: (DateTimeOffset?)null, Folder: (string?)null, Detached: false, Scope: AppPasswordScope.Files),
            (found, candidate) => CryptographicOperations.FixedTimeEquals(candidate.SecretHash, hash)
                ? (candidate.Id, candidate.LastUsedAt, candidate.Folder, candidate.FolderDetached, candidate.Scope)
                : found);
        if (user is null || match.Matched is not { } id || await lockdown.IsClosedToAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var now = time.GetUtcNow();
        if (match.Last is not { } last || now - last >= options.Value.LastUsedUpdateInterval)
        {
            await database.AppPasswords.Where(candidate => candidate.Id == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.LastUsedAt, now), cancellationToken)
                .ConfigureAwait(false);
        }

        return new VerifiedAppPassword(user, match.Folder, match.Detached, match.Scope);
    }
}
