using CommunityToolkit.Mvvm.ComponentModel;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Overview;

/// <summary>A folder that moves files, with the one under way.</summary>
public sealed partial class ProgressLine(string link) : ObservableObject
{
    // Below it, a file is over before its own bar could be read.
    private const long LargeFileBytes = 16L * 1024 * 1024;

    public string Link { get; } = link;

    /// <summary>Name of the folder, or empty when there is only one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolder))]
    public partial string Folder { get; private set; } = string.Empty;

    public bool HasFolder => Folder.Length > 0;

    [ObservableProperty]
    public partial string Files { get; private set; } = string.Empty;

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

    internal void Show(SyncProgress progress, string folder)
    {
        Folder = folder;
        Files = ProgressViewModel.FilesOf(progress);
        if (progress.IsDeleting)
        {
            FileName = string.Empty;
            return;
        }

        if (progress.Path.Length == 0)
        {
            // Between two files the last one stays: hidden for a moment, it would make the page below go up and down.
            return;
        }

        FileName = progress.Path[(progress.Path.LastIndexOf('/') + 1)..];
        FileIcon = IconCatalog.OfFile(FileName);
        DirectionIcon = progress.IsUpload ? IconKind.ArrowUp : IconKind.ArrowDown;
        Direction = UserText.Of(progress.IsUpload ? "progress.sending" : "progress.receiving");
        IsLargeFile = progress.FileSize >= LargeFileBytes;
        FilePercent = ProgressViewModel.Share(progress.FileDone, progress.FileSize);
    }
}
