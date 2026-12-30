using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Push;

/// <summary>Keeps the devices an account receives notifications on: one row per push address, at most a few per account.</summary>
internal sealed class PushDeviceRegistry(TidholdDbContext database, IOptions<PushOptions> options, TimeProvider clock)
{
    /// <summary>
    /// Saves the device of a checked <paramref name="request"/> for <paramref name="userId"/>, or returns null when the
    /// address belongs to another account and the keys do not prove it is the same browser, or when the account is gone.
    /// </summary>
    public async Task<PushSubscription?> SaveAsync(Guid userId, PushDeviceRequest request, CancellationToken cancellationToken)
    {
        var endpoint = request.Endpoint ?? string.Empty;
        var publicKey = request.PublicKey ?? string.Empty;
        var authentication = request.Authentication ?? string.Empty;
        var known = await database.PushSubscriptions.FirstOrDefaultAsync(device => device.Endpoint == endpoint, cancellationToken).ConfigureAwait(false);

        // The same browser subscribing again, perhaps signed in as someone else now: the device follows the account that asked
        // last. Its address alone is not enough to take it from another account: the keys only that browser holds must match.
        if (known is not null && known.UserId != userId
            && (!string.Equals(known.PublicKey, publicKey, StringComparison.Ordinal) || !string.Equals(known.Authentication, authentication, StringComparison.Ordinal)))
        {
            return null;
        }

        // An account deleted while its session was still open has no device: the database would refuse the row each time.
        var account = await database.Users.Where(user => user.Id == userId).Select(user => new { user.SecurityStamp }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return null;
        }

        var stamp = account.SecurityStamp ?? string.Empty;
        var saved = known is not null;
        if (known is null)
        {
            known = new PushSubscription
            {
                UserId = userId,
                Endpoint = endpoint,
                PublicKey = publicKey,
                Authentication = authentication,
                DeviceName = request.DeviceName ?? string.Empty,
                SecurityStamp = stamp,
                CreatedAt = clock.GetUtcNow(),
            };
            database.PushSubscriptions.Add(known);
        }
        else
        {
            known.UserId = userId;
            known.PublicKey = publicKey;
            known.Authentication = authentication;
            known.DeviceName = request.DeviceName ?? string.Empty;
            known.SecurityStamp = stamp;
            known.Failures = 0;
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (!saved && ConstraintViolation.IsUniqueViolation(exception))
        {
            // Two pages of the same browser subscribed at once and the other one was first: its row is the one to update.
            database.Entry(known).State = EntityState.Detached;
            return await SaveAsync(userId, request, cancellationToken).ConfigureAwait(false);
        }

        await ForgetOldestAsync(userId, known.Id, cancellationToken).ConfigureAwait(false);
        return known;
    }

    // Past the most devices allowed, the oldest are forgotten: a person who changes phones does not have to clean up. The
    // device just turned on always stays, even one moved from another account that keeps its older number.
    private Task<int> ForgetOldestAsync(Guid userId, long kept, CancellationToken cancellationToken) =>
        database.PushSubscriptions.Where(device => device.UserId == userId && device.Id != kept)
            .OrderByDescending(device => device.Id)
            .Skip(options.Value.MaximumDevicesPerUser - 1)
            .ExecuteDeleteAsync(cancellationToken);
}
