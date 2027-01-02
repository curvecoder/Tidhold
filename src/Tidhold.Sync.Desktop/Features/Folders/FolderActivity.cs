using CommunityToolkit.Mvvm.ComponentModel;
using Tidhold.Sync.Desktop.Features.Overview;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>What a linked folder does now. It changes in its row, which stays the same.</summary>
public sealed partial class FolderActivity : ObservableObject
{
    /// <summary>The state, in the language of the interface.</summary>
    [ObservableProperty]
    public partial string State { get; private set; } = string.Empty;

    /// <summary>How many files are done, or empty when none moves.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMoving))]
    public partial string Detail { get; private set; } = string.Empty;

    /// <summary>Share done, from 0 to 100.</summary>
    [ObservableProperty]
    public partial double Percent { get; private set; }

    /// <summary>Whether it does not work.</summary>
    [ObservableProperty]
    public partial bool IsTrouble { get; private set; }

    public bool IsMoving => Detail.Length > 0;

    internal void Show(ISyncLink link)
    {
        var state = LinkState.Of(link);
        var isWorking = !state.IsTrouble && link.Status?.State == SyncState.Working;
        var progress = isWorking ? link.ReadProgress() : null;
        var text = progress is { FilesTotal: > 0 } or { IsDeleting: true } ? UserText.Of("state.working") : state.Text;
        State = isWorking && link.WaitsUntil is not null ? UserText.Of("state.limited") : text;
        Detail = progress is null ? string.Empty : ProgressViewModel.FilesOf(progress);
        Percent = progress is null ? 0 : ProgressViewModel.PercentOf(progress);
        IsTrouble = state.IsTrouble;
    }
}
