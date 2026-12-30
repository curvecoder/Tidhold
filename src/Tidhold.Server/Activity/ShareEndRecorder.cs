using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Activity;

/// <summary>A share and the accounts, its owner aside, that can open it at one moment.</summary>
internal sealed record ShareReach(Guid ShareId, Guid OwnerId, string Path, IReadOnlySet<Guid> People)
{
    /// <summary>The name grantees know the share by.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
}

/// <summary>A right about to be taken back: who could open the share, whom the right was given to, and under which name.</summary>
internal sealed record ShareRevocation(ShareReach Before, IReadOnlySet<Guid> Affected, string Grantee);

/// <summary>
/// Leaves a line in the activity when a share ends, so that one never disappears without a trace (ADR 0078). Read who can open
/// the share before the change, make the change, then record: a failure of either never undoes nor blocks the change, and only loses the line.
/// </summary>
internal sealed partial class ShareEndRecorder(TidholdDbContext database, ActivityRecorder activity, TimeProvider clock, ILogger<ShareEndRecorder> logger)
{
    /// <summary>The shares among <paramref name="shareIds"/> that still exist, with the accounts that can open each of them.</summary>
    public async Task<IReadOnlyList<ShareReach>> ReadAsync(IReadOnlyCollection<Guid> shareIds) =>
        shareIds.Count == 0 ? [] : await TryAsync(async token => await ReachOfAsync(shareIds, token).ConfigureAwait(false)).ConfigureAwait(false) ?? [];

    /// <summary>Every share of an account about to be deleted.</summary>
    public async Task<IReadOnlyList<ShareReach>> ReadOwnedAsync(Guid ownerId) =>
        await TryAsync(async token => await ReachOfAsync(
            await database.Shares.Where(share => share.OwnerId == ownerId).Select(share => share.Id).ToListAsync(token).ConfigureAwait(false), token).ConfigureAwait(false)).ConfigureAwait(false) ?? [];

    /// <summary>What taking <paramref name="grant"/> back is about to change, or null when it could not be read.</summary>
    public Task<ShareRevocation?> ReadRevocationAsync(ShareGrant grant) => TryAsync(async token =>
    {
        if (await ReachOfAsync([grant.ShareId], token).ConfigureAwait(false) is not [var before])
        {
            return null;
        }

        if (grant.GroupId is not { } group)
        {
            var person = grant.UserId ?? Guid.Empty;
            return new ShareRevocation(before, new HashSet<Guid> { person }, await activity.DisplayNameAsync(person, token).ConfigureAwait(false) ?? string.Empty);
        }

        var members = await database.GroupMembers.Where(member => member.GroupId == group).Select(member => member.UserId).ToListAsync(token).ConfigureAwait(false);
        var name = await database.Groups.Where(entry => entry.Id == group).Select(entry => entry.Name).FirstOrDefaultAsync(token).ConfigureAwait(false);
        return new ShareRevocation(before, members.ToHashSet(), name ?? string.Empty);
    });

    private async Task<IReadOnlyList<ShareReach>> ReachOfAsync(IReadOnlyCollection<Guid> shareIds, CancellationToken cancellationToken)
    {
        var shares = await database.Shares.AsNoTracking().Where(share => shareIds.Contains(share.Id))
            .Select(share => new { share.Id, share.OwnerId, share.Path }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var grants = database.ShareGrants.AsNoTracking().Where(grant => shareIds.Contains(grant.ShareId));
        var direct = await grants.Where(grant => grant.UserId != null)
            .Select(grant => new { grant.ShareId, UserId = grant.UserId ?? Guid.Empty }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var throughGroups = await grants.Where(grant => grant.GroupId != null)
            .Join(database.GroupMembers, grant => grant.GroupId, member => member.GroupId, (grant, member) => new { grant.ShareId, member.UserId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var people = direct.Concat(throughGroups).ToLookup(entry => entry.ShareId, entry => entry.UserId);
        return [.. shares.Select(share => new ShareReach(share.Id, share.OwnerId, share.Path, people[share.Id].Where(user => user != share.OwnerId).ToHashSet()))];
    }

    /// <summary>Tells everyone who could open the share, and its owner, that <paramref name="actorId"/> stopped it.</summary>
    public Task RecordStoppedAsync(ShareReach share, Guid? actorId) =>
        RecordAsync(actorId, actor => share.People.Count == 0 ? [] : [.. TellPeople(share, share.People, ShareEnd.ForYou, actor), To(share.OwnerId, ShareEnd.Owned, actor, share.Path)]);

    /// <summary>
    /// Tells the owner that <paramref name="actorId"/> took a right back, and tells those it was given to who can no longer open
    /// the share. Someone who still has access through another right loses nothing.
    /// </summary>
    public async Task RecordRevokedAsync(ShareRevocation revocation, Guid? actorId)
    {
        var before = revocation.Before;
        if (await TryAsync(async token => await ReachOfAsync([before.ShareId], token).ConfigureAwait(false)).ConfigureAwait(false) is not { } after)
        {
            return;
        }

        // Among those of this right alone: another change made at the same moment tells its own people.
        var lost = before.People.Intersect(revocation.Affected).Except(after.SelectMany(share => share.People)).ToHashSet();
        await RecordAsync(actorId, actor =>
        {
            var owner = To(before.OwnerId, ShareEnd.PersonRemoved, actor, before.Path);
            owner.Person = revocation.Grantee;
            return [.. TellPeople(before, lost, ShareEnd.ForYou, actor), owner];
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Tells everyone that the shared entries are gone, deleted by <paramref name="actorId"/> or, when null, found missing. The
    /// owner's own line stays unread: one of their computers may have deleted the folder by synchronising.
    /// </summary>
    /// <param name="shares">The shares as they were.</param>
    /// <param name="actorId">Who deleted what they name, or null.</param>
    /// <param name="ownerIsGone">Whether the owner's account was deleted, and has no activity any more.</param>
    public Task RecordDeletedAsync(IReadOnlyList<ShareReach> shares, Guid? actorId, bool ownerIsGone = false) =>
        shares.All(share => share.People.Count == 0)
            ? Task.CompletedTask
            : RecordAsync(actorId, actor =>
            [
                .. shares.Where(share => share.People.Count > 0)
                    .SelectMany(share => TellPeople(share, share.People, ShareEnd.DeletedForYou, actor)
                        .Concat(ownerIsGone ? [] : [To(share.OwnerId, ShareEnd.DeletedOwned, actor, share.Path)])),
            ]);

    private async Task<T?> TryAsync<T>(Func<CancellationToken, Task<T?>> read)
        where T : class
    {
        using var deadline = activity.Deadline();
        try
        {
            return await read(deadline.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException
            || (exception is OperationCanceledException && deadline.IsCancellationRequested))
        {
            // The share must end all the same: a folder deleted on the disk must not leave its rights to the next one.
            LogNotRecorded(exception);
            return null;
        }
    }

    private static IEnumerable<ActivityEntry> TellPeople(ShareReach share, IEnumerable<Guid> people, ShareEnd end, string? actor) =>
        people.Select(person => To(person, end, actor, share.Name));

    private static ActivityEntry To(Guid recipient, ShareEnd end, string? actor, string target) =>
        new() { RecipientId = recipient, Kind = ActivityKind.FilesAdded, TargetIsFile = true, ShareEnd = end, Actor = actor, Target = target, Count = 1 };

    private async Task RecordAsync(Guid? actorId, Func<string?, IReadOnlyList<ActivityEntry>> write)
    {
        using var deadline = activity.Deadline();
        IReadOnlyList<ActivityEntry> entries = [];
        try
        {
            entries = write(await activity.DisplayNameAsync(actorId, deadline.Token).ConfigureAwait(false));
            var now = clock.GetUtcNow();
            foreach (var entry in entries)
            {
                entry.CreatedAt = now;
                if (entry.RecipientId == actorId && entry.ShareEnd is not ShareEnd.DeletedOwned)
                {
                    // Kept as a trace. Nobody needs a badge or a digest for what they have just done.
                    entry.ReadAt = now;
                    entry.DeliveredAt = now;
                }
            }

            database.ActivityEntries.AddRange(entries);
            await database.SaveChangesAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException
            || (exception is OperationCanceledException && deadline.IsCancellationRequested))
        {
            // The share has ended already. Only its trace is lost, and it must not come back with the next save of the request.
            LogNotRecorded(exception);
            foreach (var entry in entries)
            {
                database.Entry(entry).State = EntityState.Detached;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The end of a share could not be written in the activity. The change itself goes on.")]
    private partial void LogNotRecorded(Exception exception);
}
