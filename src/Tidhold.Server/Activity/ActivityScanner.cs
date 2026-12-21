using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Activity;

/// <summary>Tells owners about their links that are about to expire, and deletes the entries past the retention (ADR 0034).</summary>
internal sealed class ActivityScanner(TidholdDbContext database, IOptions<ActivityOptions> options, TimeProvider clock)
{
    public async Task ScanAsync(CancellationToken cancellationToken)
    {
        await RecordExpiringLinksAsync(cancellationToken).ConfigureAwait(false);
        await DeleteOldEntriesAsync(cancellationToken).ConfigureAwait(false);
    }

    // A link is told once: its notice time takes it out of the query, so each batch reads the next links.
    private async Task RecordExpiringLinksAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var horizon = now + settings.ExpiryNotice;
        while (true)
        {
            // A link whose downloads are used up no longer opens: its end is no news.
            var links = await database.PublicLinks
                .Where(link => link.ExpiryNoticeAt == null && link.ExpiresAt > now && link.ExpiresAt <= horizon && (link.DownloadLimit == null || link.Downloads < link.DownloadLimit))
                .OrderBy(link => link.ExpiresAt)
                .Take(settings.BatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var link in links)
            {
                link.ExpiryNoticeAt = now;
                database.ActivityEntries.Add(new ActivityEntry { RecipientId = link.OwnerId, Kind = ActivityKind.LinkExpiring, Target = link.Path, Count = 1, CreatedAt = now });
            }

            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            database.ChangeTracker.Clear();
            if (links.Count < settings.BatchSize)
            {
                return;
            }
        }
    }

    private async Task DeleteOldEntriesAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var cutoff = clock.GetUtcNow().AddDays(-settings.RetentionDays);
        while (true)
        {
            var batch = await database.ActivityEntries
                .Where(entry => entry.CreatedAt < cutoff)
                .OrderBy(entry => entry.Id)
                .Select(entry => entry.Id)
                .Take(settings.BatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count > 0)
            {
                await database.ActivityEntries.Where(entry => batch.Contains(entry.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }

            if (batch.Count < settings.BatchSize)
            {
                return;
            }
        }
    }
}
