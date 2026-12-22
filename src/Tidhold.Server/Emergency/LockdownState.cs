using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Emergency;

/// <summary>
/// The lockdown of the server for a suspected compromise (ADR 0040). Starting it signs every account out, revokes the app
/// passwords and the invitation and reset links, and while it lasts only administrators sign in and the public links answer
/// as unknown. It is kept in the database, so a restart does not end it.
/// </summary>
internal sealed class LockdownState(
    TidholdDbContext database,
    UserManager<TidholdUser> users,
    ISecurityEventLog securityLog,
    ActivityRecorder activity,
    TimeProvider clock,
    SessionRevocations revocations,
    IHostApplicationLifetime lifetime)
{
    /// <summary>What a sign-in of an account that is not an administrator answers during the lockdown.</summary>
    public const string ClosedDetail = "The server is temporarily closed. Contact your administrator.";

    public Task<bool> IsActiveAsync(CancellationToken cancellationToken) => database.Lockdowns.AnyAsync(cancellationToken);

    /// <summary>Whether the lockdown keeps <paramref name="user"/> from signing in: it lets administrators only.</summary>
    public async Task<bool> IsClosedToAsync(TidholdUser user, CancellationToken cancellationToken) =>
        await IsActiveAsync(cancellationToken).ConfigureAwait(false) && !await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false);

    public async Task<LockdownView> ReadAsync(CancellationToken cancellationToken)
    {
        var lockdown = await database.Lockdowns.AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return new LockdownView(lockdown is not null, lockdown?.StartedAt, lockdown?.StartedBy);
    }

    /// <summary>Starts the lockdown at the request of tidholdctl, or starts it again when it already runs.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // One write transaction: an account changed or a link issued at the same moment either comes before and is ended, or
        // comes after and meets the lockdown already stored.
        var now = clock.GetUtcNow();
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (!await IsActiveAsync(cancellationToken).ConfigureAwait(false))
            {
                database.Lockdowns.Add(new ServerLockdown { StartedAt = now, StartedBy = ActivityRecorder.ControlToolName });
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            // A new security stamp ends every session at its next check, the re-authentication marks with it. The time of the
            // revocation makes that check come on the next request, whatever interval a stolen session may have set.
            foreach (var user in await users.Users.ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                user.SessionsRevokedAt = now;
                await users.UpdateSecurityStampAsync(user).ConfigureAwait(false);
            }

            // A stolen app password or API token is a likely way in, and invitation or reset links may have been issued from
            // a stolen session. Recovery links come from tidholdctl only, and are kept. Every token goes, administrators'
            // too: a monitoring token is made again in a minute, a stolen one must not outlive the lockdown (ADR 0041).
            await database.AppPasswords.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await database.ApiTokens.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await database.AccountLinks.Where(link => link.Purpose != AccountLinkPurpose.AdministratorRecovery).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        revocations.Record(now);
        securityLog.Record(new SecurityEvent(SecurityEventKind.LockdownStarted, null, ActivityRecorder.ControlToolName, [new("by", ActivityRecorder.ControlToolName)]));
        await activity.RecordLockdownStartedAsync(lifetime.ApplicationStopping).ConfigureAwait(false);
    }

    /// <summary>Ends the lockdown. False when there was none, and nothing is logged then.</summary>
    public async Task<bool> LiftAsync(LockdownAuthor author, CancellationToken cancellationToken)
    {
        if (await database.Lockdowns.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 0)
        {
            return false;
        }

        securityLog.Record(new SecurityEvent(SecurityEventKind.LockdownLifted, author.ClientAddress, author.Path, [new("by", author.By)]));

        // The lockdown is already lifted when this runs. Following the client's token would let whoever lifted it drop the
        // connection and keep the other administrators from hearing of it, so only the server shutting down stops it.
        await activity.RecordLockdownLiftedAsync(author.ActorId, lifetime.ApplicationStopping).ConfigureAwait(false);
        return true;
    }
}
