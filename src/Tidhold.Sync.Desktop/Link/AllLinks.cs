using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>Several linked folders told as one, for the first page and the icon near the clock.</summary>
internal static class AllLinks
{
    /// <summary>The link whose state matters most to the user: one in trouble, then one that waits or works.</summary>
    public static ISyncLink? Leading(IReadOnlyList<ISyncLink> links) => links.OrderBy(Rank).ThenBy(link => link.Status?.LastSuccess).FirstOrDefault();

    /// <summary>Files of every link that moves, or null when none does.</summary>
    public static SyncProgress? ReadProgress(IEnumerable<ISyncLink> links)
    {
        var moving = links.Select(link => link.ReadProgress()).OfType<SyncProgress>().ToList();
        if (moving.Count < 2)
        {
            return moving.FirstOrDefault();
        }

        var speed = moving.Sum(progress => progress.BytesPerSecond);
        var (done, total) = (moving.Sum(progress => progress.BytesDone), moving.Sum(progress => progress.BytesTotal));
        var isKnown = speed > 0 && moving.TrueForAll(progress => progress.Remaining is not null);
        return moving[0] with
        {
            FilesDone = moving.Sum(progress => progress.FilesDone),
            FilesTotal = moving.Sum(progress => progress.FilesTotal),
            BytesDone = done,
            BytesTotal = total,
            BytesPerSecond = speed,
            Remaining = isKnown ? new TimeSpan((long)((double)(total - done) / speed * TimeSpan.TicksPerSecond)) : null,
        };
    }

    /// <summary>The last changes of every link, the newest first. Those of an added folder begin with its name.</summary>
    public static IReadOnlyList<SyncChange> ReadChanges(IReadOnlyList<ISyncLink> links, int count) => links switch
    {
        [var only] => only.Changes,
        _ => [.. links.SelectMany(link => link.Changes.Select(change => change with { Path = PathIn(link.Profile, change.Path) })).OrderByDescending(change => change.At).Take(count)],
    };

    /// <summary>A path the user can tell from those of the other folders.</summary>
    public static string PathIn(SyncProfile profile, string path) => profile.Main.Length > 0 ? $"{LabelOf(profile)}/{path}" : path;

    /// <summary>Name of a linked folder.</summary>
    public static string LabelOf(SyncProfile profile) => Path.GetFileName(profile.Folder) is { Length: > 0 } name ? name : profile.Folder;

    private static int Rank(ISyncLink link) => link switch
    {
        _ when link.Problem is not null || link.Failure is not null => 0,
        { IsPaused: true } => 7,
        _ => link.Status?.State switch
        {
            SyncState.SignInRefused => 1,
            SyncState.FolderUnavailable or SyncState.FolderGone => 2,
            SyncState.NeedsAgreement => 3,
            SyncState.Offline => 4,
            SyncState.UpToDate or SyncState.HasProblems => 6,
            _ => 5,
        },
    };
}
