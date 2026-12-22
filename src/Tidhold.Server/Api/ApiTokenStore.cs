using System.Net;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Access;
using Tidhold.Server.Blocking;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;

namespace Tidhold.Server.Api;

/// <summary>The API tokens of the accounts: created, listed, revoked and checked (ADR 0041).</summary>
internal sealed class ApiTokenStore(TidholdDbContext database, LockdownState lockdown, IOptions<ApiTokenOptions> options, TimeProvider time)
{
    private const char NetworkSeparator = '\n';

    // Compared when no token has the public id, so that an unknown id takes as long as a wrong secret.
    private static readonly byte[] AbsentHash = new byte[ApiTokenSecret.HashLength];

    public async Task<List<ApiTokenView>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var tokens = await database.ApiTokens.AsNoTracking()
            .Where(token => token.UserId == userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. tokens.OrderByDescending(token => token.CreatedAt).Select(token => new ApiTokenView(
            token.Id, token.Name, ApiScopeNames.NamesOf(token.Scopes), NetworksOf(token.Networks), token.CreatedAt, token.ExpiresAt, token.LastUsedAt))];
    }

    public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        database.ApiTokens.CountAsync(token => token.UserId == userId, cancellationToken);

    /// <summary>Tokens per account, for the administration list.</summary>
    public Task<Dictionary<Guid, int>> CountsAsync(CancellationToken cancellationToken) =>
        database.ApiTokens
            .GroupBy(token => token.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.UserId, entry => entry.Count, cancellationToken);

    /// <summary>
    /// Stores a new token and returns it in clear, the only time it is seen, or null when the account already holds
    /// <c>MaximumPerAccount</c>. The count and the insert run in one write transaction, which Entity Framework opens with
    /// <c>BEGIN IMMEDIATE</c>: two requests at the same moment run one after the other, and the second sees the first token.
    /// </summary>
    public async Task<CreatedApiToken?> CreateAsync(Guid userId, ApiTokenSpecification specification, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (await CountAsync(userId, cancellationToken).ConfigureAwait(false) >= options.Value.MaximumPerAccount)
            {
                return null;
            }

            var (secret, publicId) = ApiTokenSecret.Create();
            var now = time.GetUtcNow();
            var token = new ApiToken
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Name = specification.Name,
                PublicId = publicId,
                SecretHash = ApiTokenSecret.Hash(secret),
                Scopes = specification.Scopes,
                Networks = string.Join(NetworkSeparator, specification.Networks),
                CreatedAt = now,
                ExpiresAt = now.AddDays(specification.ExpiresInDays),
            };
            database.ApiTokens.Add(token);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new CreatedApiToken(token.Id, token.Name, secret, ApiScopeNames.NamesOf(token.Scopes), specification.Networks, token.CreatedAt, token.ExpiresAt);
        }
    }

    public async Task<bool> RevokeAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        await database.ApiTokens.Where(token => token.Id == id && token.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0;

    public Task<int> RevokeAllAsync(Guid userId, CancellationToken cancellationToken) =>
        database.ApiTokens.Where(token => token.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    /// The account and rights a received token opens, or null. A token past its end, of a disabled account, of an account the
    /// lockdown closes, or sent from outside its networks opens nothing.
    /// </summary>
    public async Task<ApiTokenGrant?> VerifyAsync(string received, IPAddress? clientAddress, CancellationToken cancellationToken)
    {
        if (ApiTokenSecret.PublicIdOf(received) is not { } publicId)
        {
            return null;
        }

        var stored = await database.ApiTokens.AsNoTracking()
            .Where(token => token.PublicId == publicId)
            .Select(token => new { token.Id, token.UserId, token.SecretHash, token.Scopes, token.Networks, token.ExpiresAt, token.LastUsedAt })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // The secret is compared in fixed time, so the answer time tells nothing about how close a guess came.
        var matches = CryptographicOperations.FixedTimeEquals(stored?.SecretHash ?? AbsentHash, ApiTokenSecret.Hash(received));
        var now = time.GetUtcNow();
        if (stored is null || !matches || stored.ExpiresAt <= now || !AllowsFrom(stored.Networks, clientAddress))
        {
            return null;
        }

        var user = await database.Users.FirstOrDefaultAsync(candidate => candidate.Id == stored.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || user.IsDisabled || await lockdown.IsClosedToAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        if (stored.LastUsedAt is not { } last || now - last >= options.Value.LastUsedUpdateInterval)
        {
            await database.ApiTokens.Where(token => token.Id == stored.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.LastUsedAt, now), cancellationToken)
                .ConfigureAwait(false);
        }

        return new ApiTokenGrant(stored.Id, user, stored.Scopes);
    }

    private static IReadOnlyList<string> NetworksOf(string stored) => stored.Split(NetworkSeparator, StringSplitOptions.RemoveEmptyEntries);

    // Rows are validated when stored, so an unreadable one was changed by hand. The token then fails closed: it keeps the
    // networks that can be read, and with none left it is accepted from nowhere.
    private static bool AllowsFrom(string stored, IPAddress? clientAddress)
    {
        var entries = NetworksOf(stored);
        var networks = entries.Select(BlockedRange.Parse).OfType<IPNetwork>().ToList();
        return new NetworkAllowList(networks, hasUnreadableEntries: networks.Count != entries.Count).Allows(clientAddress);
    }
}

/// <summary>What a valid token opens: its account and its rights.</summary>
internal sealed record ApiTokenGrant(Guid TokenId, TidholdUser User, ApiScopes Scopes);
