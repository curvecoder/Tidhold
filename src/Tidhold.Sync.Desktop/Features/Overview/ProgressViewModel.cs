using CommunityToolkit.Mvvm.ComponentModel;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Overview;

/// <summary>How far the synchronisation is, in the words of the page.</summary>
public sealed partial class ProgressViewModel : ObservableObject
{
    // Below it, a file is over before its own bar could be read.
    private const long LargeFileBytes = 16L * 1024 * 1024;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFile))]
    public partial string FileName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IconKind FileIcon { get; private set; }

    [ObservableProperty]
    public partial IconKind DirectionIcon { get; private set; }

    [ObservableProperty]
    public partial string Direction { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLargeFile { get; private set; }

    [ObservableProperty]
    public partial double FilePercent { get; private set; }

    public bool HasFile => FileName.Length > 0;

    internal void Show(SyncProgress progress)
    {
        // Many small files weigh little: with the bytes alone, the bar would stand still while they go.
        Percent = progress.BytesTotal > 0 ? Share(progress.BytesDone, progress.BytesTotal) : Share(progress.FilesDone, progress.FilesTotal);
        Files = UserText.Of("progress.files", progress.FilesDone, progress.FilesTotal);
        Volume = UserText.Of("progress.volume", UserText.OfSize(progress.BytesDone), UserText.OfSize(progress.BytesTotal));
        var speed = progress.BytesPerSecond > 0 ? UserText.Of("progress.speed", UserText.OfSize(progress.BytesPerSecond)) : string.Empty;
        Pace = progress.Remaining is { } remaining ? $"{speed}, {UserText.OfRemaining(remaining)}" : speed;

        FileName = progress.Path[(progress.Path.LastIndexOf('/') + 1)..];
        FileIcon = IconCatalog.OfFile(FileName);
        DirectionIcon = progress.IsUpload ? IconKind.ArrowUp : IconKind.ArrowDown;
        Direction = UserText.Of(progress.IsUpload ? "progress.sending" : "progress.receiving");
        IsLargeFile = progress.FileSize >= LargeFileBytes;
        FilePercent = Share(progress.FileDone, progress.FileSize);
    }

    private static double Share(long done, long total) => total > 0 ? 100.0 * done / total : 0;
}
