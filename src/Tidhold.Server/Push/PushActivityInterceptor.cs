using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tidhold.Server.Activity;

namespace Tidhold.Server.Push;

/// <summary>
/// Sends a notification for each new activity entry about a share or received files, once the entry is saved. Entries are
/// added by several services, some of which leave the saving to their caller, and a grant refused at the save must notify
/// no one: the save itself is the one place that knows.
/// </summary>
internal sealed class PushActivityInterceptor(PushQueue queue) : SaveChangesInterceptor
{
    private readonly ConditionalWeakTable<DbContext, List<ActivityEntry>> _pending = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Send(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Send(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Forget(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    // Entity Framework tells a cancelled save apart from a failed one. Its entries were not written either.
    public override void SaveChangesCanceled(DbContextEventData eventData) => Forget(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    /// <summary>The notice of an entry, or null for a kind that is not pushed.</summary>
    internal static PushNotice? NoticeOf(ActivityEntry entry)
    {
        PushKinds? kind = entry.Kind switch
        {
            // Written for the trace alone: its recipient did it.
            _ when entry.ReadAt is not null => null,

            // A warning about protected files, which goes with no choice the user made about shares.
            ActivityKind.FilesAdded when entry.WasRefused => PushKinds.None,
            ActivityKind.Shared or ActivityKind.FilesAdded => PushKinds.Shares,
            ActivityKind.DropReceived => PushKinds.Drops,
            _ => null,
        };
        return kind is { } pushed
            ? new PushNotice(entry.RecipientId, pushed, "New activity in Tidhold", ActivityDigestWriter.SentenceOf(entry), TranslateBody: true, "/#/activity", "activity")
            : null;
    }

    private void Collect(DbContext? context)
    {
        if (context is null || !queue.IsAvailable)
        {
            return;
        }

        var added = context.ChangeTracker.Entries<ActivityEntry>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity).ToList();
        if (added.Count > 0)
        {
            _pending.AddOrUpdate(context, added);
        }
    }

    private void Send(DbContext? context)
    {
        if (context is null || !_pending.TryGetValue(context, out var entries))
        {
            return;
        }

        _pending.Remove(context);
        foreach (var notice in entries.Select(NoticeOf).OfType<PushNotice>())
        {
            queue.Enqueue(notice);
        }
    }

    private void Forget(DbContext? context)
    {
        if (context is not null)
        {
            _pending.Remove(context);
        }
    }
}
