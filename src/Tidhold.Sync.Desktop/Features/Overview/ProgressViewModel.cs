using CommunityToolkit.Mvvm.ComponentModel;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Overview;

/// <summary>How far the synchronisation is, in the words of the page: all the folders together, then each one.</summary>
public sealed partial class ProgressViewModel : ObservableObject
{
    /// <summary>Share done, from 0 to 100.</summary>
    [ObservableProperty]
    public partial double Percent { get; private set; }

    [ObservableProperty]
    public partial string Files { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Volume { get; private set; } = string.Empty;

    /// <summary>Speed and time left, or empty until they can be told.</summary>
    [ObservableProperty]
    public partial string Pace { get; private set; } = string.Empty;

    /// <summary>Whether files are sent, received or deleted, and not only compared.</summary>
    internal bool IsCopying { get; private set; }

    /// <summary>A line for each folder that moves files.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ProgressLine> Lines { get; private set; } = [];

    /// <summary>Shows how far the links that move files are.</summary>
    /// <param name="moving">These links.</param>
    /// <param name="isNamed">Whether there are several folders to tell apart.</param>
    internal void Show(IReadOnlyList<(ISyncLink Link, SyncProgress Progress)> moving, bool isNamed)
    {
        var total = AllLinks.Total([.. moving.Select(pair => pair.Progress)]);
        Percent = PercentOf(total);
        IsCopying = total.FilesTotal > 0 || total.IsDeleting;
        Files = FilesOf(total);
        Volume = VolumeOf(total);
        var speed = total.BytesPerSecond > 0 ? UserText.Of("progress.speed", UserText.OfSize(total.BytesPerSecond)) : string.Empty;
        Pace = total.Remaining is { } remaining ? $"{speed}, {UserText.OfRemaining(remaining)}" : speed;

        // A line keeps its place while its folder moves files: made again at each look, it would blink.
        var lines = moving.Select(pair => Lines.FirstOrDefault(line => string.Equals(line.Link, pair.Link.Name, StringComparison.Ordinal)) ?? new ProgressLine(pair.Link.Name)).ToList();
        foreach (var (line, (link, progress)) in lines.Zip(moving))
        {
            line.Show(progress, isNamed ? AllLinks.LabelOf(link.Profile) : string.Empty);
        }

        if (!lines.SequenceEqual(Lines))
        {
            Lines = lines;
        }
    }

    private static string VolumeOf(SyncProgress progress)
    {
        if (progress.FilesTotal == 0 || progress.IsDeleting)
        {
            return string.Empty;
        }

        var volume = UserText.Of("progress.volume", UserText.OfSize(progress.BytesDone), UserText.OfSize(progress.BytesTotal));
        var left = progress.ComparedTotal - progress.ComparedDone;
        return left > 0 ? $"{volume}, {UserText.Of("progress.toCompare", left)}" : volume;
    }

    // Many small files weigh little: with the bytes alone, the bar would stand still while they go.
    // What is compared has no bytes to count.
    internal static double PercentOf(SyncProgress progress) => progress switch
    {
        { IsDeleting: true } => Share(progress.DeletedDone, progress.DeletedTotal),
        { ComparedTotal: > 0 } => Share(progress.FilesDone + progress.ComparedDone, progress.FilesTotal + progress.ComparedTotal),
        { BytesTotal: > 0 } => Share(progress.BytesDone, progress.BytesTotal),
        _ => Share(progress.FilesDone, progress.FilesTotal),
    };

    internal static string FilesOf(SyncProgress progress) => progress switch
    {
        { IsDeleting: true } => UserText.Of("progress.deleted", progress.DeletedDone, progress.DeletedTotal),
        { FilesTotal: 0 } => UserText.Of("progress.compared", progress.ComparedDone, progress.ComparedTotal),
        _ => UserText.Of("progress.files", progress.FilesDone, progress.FilesTotal),
    };

    internal static double Share(long done, long total) => total > 0 ? 100.0 * done / total : 0;
}
