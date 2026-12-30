using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Activity;

/// <summary>Writes the entries of the activity feed where something happens (ADR 0034).</summary>
internal sealed partial class ActivityRecorder(TidholdDbContext database, IOptions<ActivityOptions> options, TimeProvider clock, ILogger<ActivityRecorder> logger)
{
    /// <summary>Actor shown for a change made with tidholdctl, which runs without an account.</summary>
    public const string ControlToolName = "tidholdctl";

    /// <summary>
    /// The time an entry may take once the change it tells about is done, to pass to <see cref="RecordShareUploadAsync"/> and
    /// <see cref="RecordDropAsync"/>. It is not the request's token: a visitor who leaves once their files are in must not
    /// cancel the entry, and a slow write must not hold up the answer they wait for.
    /// </summary>
    public CancellationTokenSource Deadline() => new(options.Value.RecordTimeout, clock);

    /// <summary>
    /// Adds, without saving, a <see cref="ActivityKind.Shared"/> entry for the user given a new right, or for each member of the
    /// group but the actor and the owner: the caller saves them with the grant, so a refused grant leaves no entry.
    /// </summary>
    public async Task AddSharedAsync(Share share, Guid? actorId, Guid? userId, Guid? groupId, CancellationToken cancellationToken)
    {
        List<Guid> recipients = userId is { } user
            ? [user]
            : await database.GroupMembers
                .Where(member => member.GroupId == groupId && member.UserId != actorId && member.UserId != share.OwnerId)
                .Select(member => member.UserId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        if (recipients.Count == 0)
        {
            return;
        }

        var actor = await DisplayNameAsync(actorId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();

        // Named as the grantees see the share: its folder's or file's name, never where it sits in the owner's home.
        var name = share.Path[(share.Path.LastIndexOf('/') + 1)..];

        // The same folder shared twice within the grouping window is one piece of news, unless its recipient was told in between
        // that it ended: the feed must not finish on an end that no longer holds (ADR 0078).
        var since = now - options.Value.GroupingWindow;
        var told = await database.ActivityEntries
            .Where(entry => recipients.Contains(entry.RecipientId) && entry.Kind == ActivityKind.Shared && entry.Actor == actor && entry.Target == name
                && entry.ReadAt == null && entry.DeliveredAt == null && entry.CreatedAt >= since
                && !database.ActivityEntries.Any(end => end.RecipientId == entry.RecipientId && end.Target == name && end.Id > entry.Id
                    && (end.ShareEnd == ShareEnd.ForYou || end.ShareEnd == ShareEnd.DeletedForYou)))
            .Select(entry => entry.RecipientId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        database.ActivityEntries.AddRange(recipients.Except(told).Select(recipient => new ActivityEntry
        {
            RecipientId = recipient,
            Kind = ActivityKind.Shared,
            Actor = actor,
            Target = name,
            Count = 1,
            CreatedAt = now,
        }));
    }

    /// <summary>Tells the owner of a share that someone else added a file to it, or saved the file it shares. The owner's own files are not news to them.</summary>
    /// <param name="cancellationToken">The <see cref="Deadline"/> of the entry.</param>
    public async Task RecordShareUploadAsync(Guid shareId, Guid uploaderId, CancellationToken cancellationToken)
    {
        try
        {
            var share = await database.Shares.AsNoTracking()
                .Where(entry => entry.Id == shareId)
                .Select(entry => new { entry.OwnerId, entry.Path, entry.IsFile })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (share is null || share.OwnerId == uploaderId)
            {
                return;
            }

            var actor = await DisplayNameAsync(uploaderId, cancellationToken).ConfigureAwait(false);
            await RecordGroupedAsync(new ActivityEntry { RecipientId = share.OwnerId, Kind = ActivityKind.FilesAdded, Actor = actor, Target = share.Path, TargetIsFile = share.IsFile, Count = 1 }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException
            || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            // The file is in place already: a busy or slow database must not turn its upload into a failure. Only the entry is lost.
            LogNotRecorded(exception, ActivityKind.FilesAdded);
        }
    }

    /// <summary>Tells the owner of a drop link that visitors sent files through it.</summary>
    /// <param name="cancellationToken">The <see cref="Deadline"/> of the entry.</param>
    public async Task RecordDropAsync(Guid ownerId, string folder, int count, CancellationToken cancellationToken)
    {
        try
        {
            await RecordGroupedAsync(new ActivityEntry { RecipientId = ownerId, Kind = ActivityKind.DropReceived, Target = folder, Count = count }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException
            || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            // The files are in place already and the visitor is told so. Only the entry is lost.
            LogNotRecorded(exception, ActivityKind.DropReceived);
        }
    }

    /// <summary>Tells the owner that a change of a protected folder was refused (ADR 0076).</summary>
    /// <param name="ownerId">Account that owns the folder.</param>
    /// <param name="folder">The protected folder, in the owner's home.</param>
    /// <param name="actorId">Who tried, or null for a device or a program of the owner.</param>
    /// <param name="cancellationToken">The <see cref="Deadline"/> of the entry.</param>
    public async Task RecordRefusedChangeAsync(Guid ownerId, string folder, Guid? actorId, CancellationToken cancellationToken)
    {
        try
        {
            var actor = await DisplayNameAsync(actorId, cancellationToken).ConfigureAwait(false);
            await RecordGroupedAsync(
                new ActivityEntry { RecipientId = ownerId, Kind = ActivityKind.FilesAdded, WasRefused = true, TargetIsFile = true, Actor = actor, Target = folder, Count = 1 }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException
            || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            // The change is refused all the same. Only the entry is lost.
            LogNotRecorded(exception, ActivityKind.FilesAdded);
        }
    }

    /// <summary>
    /// Tells every other active administrator that <paramref name="actorId"/> changed a sensitive setting (ADR 0037). The entry
    /// reaches them in the feed and in their digests, so a change made from a stolen session does not go unseen.
    /// </summary>
    public async Task RecordSettingChangedAsync(Guid actorId, string key, CancellationToken cancellationToken)
    {
        var actor = await DisplayNameAsync(actorId, cancellationToken).ConfigureAwait(false);
        await RecordForAdministratorsAsync(actorId, actor, ActivityKind.SettingChanged, key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tells every active administrator but the actor that an allowed networks list changed (ADR 0039).
    /// <paramref name="actorId"/> is null when tidholdctl emptied the list, which is then named as the actor.
    /// </summary>
    public async Task RecordAllowedNetworksChangedAsync(Guid? actorId, string list, CancellationToken cancellationToken)
    {
        var actor = actorId is null ? ControlToolName : await DisplayNameAsync(actorId, cancellationToken).ConfigureAwait(false);
        await RecordForAdministratorsAsync(actorId, actor, ActivityKind.AllowedNetworksChanged, list, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Tells every active administrator that the server banned a network after repeated sign-in lockouts (ADR 0039).</summary>
    public Task RecordAddressBannedAsync(string network, CancellationToken cancellationToken) =>
        RecordForAdministratorsAsync(actorId: null, actorName: null, ActivityKind.AddressBanned, network, cancellationToken);

    /// <summary>Tells every active administrator that tidholdctl put the server in lockdown (ADR 0040).</summary>
    public Task RecordLockdownStartedAsync(CancellationToken cancellationToken) =>
        RecordForAdministratorsAsync(actorId: null, ControlToolName, ActivityKind.LockdownStarted, string.Empty, cancellationToken);

    /// <summary>
    /// Tells every active administrator but the actor that the lockdown was lifted (ADR 0040). <paramref name="actorId"/> is
    /// null when tidholdctl lifted it.
    /// </summary>
    public async Task RecordLockdownLiftedAsync(Guid? actorId, CancellationToken cancellationToken)
    {
        var actor = actorId is null ? ControlToolName : await DisplayNameAsync(actorId, cancellationToken).ConfigureAwait(false);
        await RecordForAdministratorsAsync(actorId, actor, ActivityKind.LockdownLifted, string.Empty, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tells every other active administrator that the account <paramref name="userName"/> was taken back with a recovery link
    /// (ADR 0040), so that a recovery nobody asked for does not go unseen.
    /// </summary>
    public Task RecordAdministratorRecoveredAsync(Guid userId, string userName, CancellationToken cancellationToken) =>
        RecordForAdministratorsAsync(userId, actorName: null, ActivityKind.AdministratorRecovered, userName, cancellationToken);

    private async Task RecordForAdministratorsAsync(Guid? actorId, string? actorName, ActivityKind kind, string target, CancellationToken cancellationToken)
    {
        var administratorRole = AccountRoles.Administrator.ToUpperInvariant();
        var links = database.UserRoles.Where(link => database.Roles.Any(role => role.Id == link.RoleId && role.NormalizedName == administratorRole));

        // Compared only when there is an actor: SQL compares nothing equal to NULL, which would leave out every recipient.
        if (actorId is { } actor)
        {
            links = links.Where(link => link.UserId != actor);
        }

        var recipients = await links
            .Join(database.Users.Where(user => !user.IsDisabled), link => link.UserId, user => user.Id, (_, user) => user.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (recipients.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        database.ActivityEntries.AddRange(recipients.Select(recipient => new ActivityEntry
        {
            RecipientId = recipient,
            Kind = kind,
            Actor = actorName,
            Target = target,
            Count = 1,
            CreatedAt = now,
        }));
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Raises the count of the unread and undelivered entry of the same kind, recipient, actor and target created within the
    /// grouping window, or adds the entry. An entry already read or sent in a digest is left as it was, so a new one tells
    /// what came after.
    /// </summary>
    private async Task RecordGroupedAsync(ActivityEntry entry, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var since = now - options.Value.GroupingWindow;
        var open = database.ActivityEntries.Where(existing => existing.RecipientId == entry.RecipientId && existing.Kind == entry.Kind
            && existing.Actor == entry.Actor && existing.Target == entry.Target && existing.TargetIsFile == entry.TargetIsFile && existing.WasRefused == entry.WasRefused && existing.ShareEnd == entry.ShareEnd && existing.ReadAt == null && existing.DeliveredAt == null);
        var latest = await open.Where(existing => existing.CreatedAt >= since)
            .OrderByDescending(existing => existing.Id)
            .Select(existing => (long?)existing.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // The same filter again in the update: an entry read or delivered meanwhile is not raised, and a new one is added.
        var count = entry.Count;
        if (latest is { } id && await open.Where(existing => existing.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(existing => existing.Count, existing => existing.Count + count), cancellationToken)
            .ConfigureAwait(false) > 0)
        {
            return;
        }

        entry.CreatedAt = now;
        database.ActivityEntries.Add(entry);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The display name of an account as it is now, or null without one.</summary>
    public async Task<string?> DisplayNameAsync(Guid? userId, CancellationToken cancellationToken) =>
        userId is { } id
            ? await database.Users.AsNoTracking().Where(user => user.Id == id).Select(user => user.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "An activity entry ({Kind}) could not be written. The change itself went through.")]
    private partial void LogNotRecorded(Exception exception, ActivityKind kind);
}
