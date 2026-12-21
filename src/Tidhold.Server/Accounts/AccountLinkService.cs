using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>Issues and redeems the single-use links that set the password of an account.</summary>
internal sealed class AccountLinkService(TidholdDbContext database, TimeProvider timeProvider, IOptions<AccountOptions> options)
{
    /// <summary>Creates a link, replacing any earlier link of the same purpose for this account.</summary>
    public async Task<IssuedAccountLink> IssueAsync(Guid userId, AccountLinkPurpose purpose, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        // Only the newest link works, so a link handed to the wrong person is cancelled by issuing another. Expired rows go too.
        await database.AccountLinks
            .Where(link => (link.UserId == userId && link.Purpose == purpose) || link.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        var (token, hash) = RandomToken.Create();
        var lifetime = purpose == AccountLinkPurpose.Invitation ? options.Value.InvitationLifetime : options.Value.ResetLinkLifetime;
        var link = new AccountLink { Id = Guid.NewGuid(), UserId = userId, Purpose = purpose, TokenHash = hash, CreatedAt = now, ExpiresAt = now + lifetime };
        database.AccountLinks.Add(link);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new IssuedAccountLink(token, link.ExpiresAt);
    }

    /// <summary>The link a token opens, or null when the token is unknown, used or expired.</summary>
    public async Task<AccountLink?> FindAsync(string token, CancellationToken cancellationToken)
    {
        if (RandomToken.HashOf(token) is not { } hash)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        return await database.AccountLinks.AsNoTracking()
            .SingleOrDefaultAsync(link => link.TokenHash == hash && link.ExpiresAt > now, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken) =>
        database.AccountLinks.Where(link => link.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>Removes the link, and false when another request used it first.</summary>
    public async Task<bool> ConsumeAsync(AccountLink link, CancellationToken cancellationToken) =>
        await database.AccountLinks.Where(row => row.Id == link.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 1;
}
