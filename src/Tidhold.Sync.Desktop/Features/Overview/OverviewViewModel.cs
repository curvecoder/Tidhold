using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Overview;

/// <summary>A change made on one side to follow the other.</summary>
/// <param name="Name">Name of the file or of the folder.</param>
/// <param name="Folder">Folder that holds it, or empty at the top.</param>
/// <param name="Icon">Icon of its kind.</param>
/// <param name="ChangeIcon">Icon of the change.</param>
/// <param name="Change">What was done, in the language of the interface.</param>
/// <param name="Time">When, as the user reads a time.</param>
public sealed record ChangeRow(string Name, string Folder, IconKind Icon, IconKind ChangeIcon, string Change, string Time)
{
    public string Extension => Icon == IconKind.Folder ? string.Empty : Path.GetExtension(Name).TrimStart('.');

    public bool HasExtension => Extension.Length > 0;

    public bool HasFolder => Folder.Length > 0;
}

/// <summary>The first page: whether the files are up to date, what waits for the user, and the last changes.</summary>
public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly TimeProvider _clock;
    private readonly Action _review;
    private IReadOnlyList<SyncChange> _shown = [];

    /// <summary>Shows the synchronisation as it is.</summary>
    /// <param name="host">The synchronisation.</param>
    /// <param name="desk">Opens the folder.</param>
    /// <param name="clock">Tells a change of today from an older one.</param>
    /// <param name="review">Shows the page of what waits for the user.</param>
    internal OverviewViewModel(ISyncHost host, IDesk desk, TimeProvider clock, Action review)
    {
        (_host, _desk, _clock, _review) = (host, desk, clock, review);
        Show(waiting: 0);
    }

    [ObservableProperty]
    public partial string State { get; private set; } = string.Empty;

    /// <summary>When the files were last checked, or what to do about a trouble.</summary>
    [ObservableProperty]
    public partial string Detail { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IconKind StateIcon { get; private set; }

    [ObservableProperty]
    public partial bool IsTrouble { get; private set; }

    /// <summary>How far the round is, or null when no file goes one way or the other.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMoving), nameof(IsComparing))]
    public partial ProgressViewModel? Progress { get; private set; }

    /// <summary>Whether a round runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComparing))]
    [NotifyCanExecuteChangedFor(nameof(SynchroniseCommand))]
    public partial bool IsWorking { get; private set; }

    public bool IsMoving => Progress is not null;

    /// <summary>Both sides are being read: how much there is to do is not known yet.</summary>
    public bool IsComparing => IsWorking && Progress is null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SynchroniseCommand))]
    public partial bool IsPaused { get; private set; }

    /// <summary>What needs the user, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsAttention))]
    public partial string Attention { get; private set; } = string.Empty;

    public bool NeedsAttention => Attention.Length > 0;

    [ObservableProperty]
    public partial string Folder { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    public partial IReadOnlyList<ChangeRow> Changes { get; private set; } = [];

    public bool HasChanges => Changes.Count > 0;

    private bool CanSynchronise => !IsWorking && !IsPaused;

    /// <summary>Shows what the last round told.</summary>
    /// <param name="waiting">Number of things that wait for the user.</param>
    internal void Show(int waiting)
    {
        var status = _host.Status;
        Folder = _host.Profile?.Folder ?? string.Empty;
        IsPaused = _host.IsPaused;
        IsWorking = status?.State == SyncState.Working;
        Attention = waiting switch
        {
            0 => string.Empty,
            1 => UserText.Of("attention.one"),
            _ => UserText.Of("attention.many", waiting),
        };
        (State, Detail, StateIcon, IsTrouble) = Describe(status, waiting);
        ShowProgress();
        if (!ReferenceEquals(_shown, _host.Changes))
        {
            _shown = _host.Changes;
            Changes = [.. _shown.Select(RowOf)];
        }
    }

    internal void ShowProgress()
    {
        if (!IsWorking || _host.ReadProgress() is not { } progress)
        {
            Progress = null;
            return;
        }

        Progress ??= new ProgressViewModel();
        Progress.Show(progress);
        State = UserText.Of("state.working");
    }

    [RelayCommand(CanExecute = nameof(CanSynchronise))]
    private void Synchronise() => _host.Synchronise();

    [RelayCommand]
    private Task PauseAsync() => _host.PauseAsync();

    [RelayCommand]
    private Task ResumeAsync() => _host.ResumeAsync();

    [RelayCommand]
    private Task OpenFolderAsync() => _desk.OpenFolderAsync(Folder);

    [RelayCommand]
    private void Review() => _review();

    private (string State, string Detail, IconKind Icon, bool IsTrouble) Describe(SyncStatus? status, int waiting)
    {
        if (_host.Problem is { } problem)
        {
            return (UserText.Of("state.stopped"), ProblemText.Of(problem), IconKind.Close, true);
        }

        if (_host.Failure is { } failure)
        {
            return (UserText.Of("state.stopped"), failure, IconKind.Close, true);
        }

        if (_host.IsPaused)
        {
            return (UserText.Of("state.paused"), UserText.Of("state.pausedDetail"), IconKind.Pause, false);
        }

        var seen = status?.LastSuccess is { } last ? UserText.Of("state.checked", Moment(last)) : string.Empty;
        return status?.State switch
        {
            SyncState.UpToDate or SyncState.HasProblems => (UserText.Of(waiting > 0 ? "state.restUpToDate" : "state.upToDate"), seen, IconKind.Check, false),
            SyncState.NeedsAgreement => (UserText.Of("state.needsAgreement"), seen, IconKind.Pause, false),
            SyncState.Offline => (UserText.Of("state.offline"), UserText.Of("state.offlineDetail"), IconKind.RefreshCw, true),
            SyncState.SignInRefused => (UserText.Of("state.signInRefused"), UserText.Of("state.signInRefusedDetail"), IconKind.Close, true),
            SyncState.FolderUnavailable => (UserText.Of("state.folderUnavailable"), UserText.Of("state.folderUnavailableDetail"), IconKind.Close, true),
            _ => (UserText.Of("state.comparing"), seen, IconKind.RefreshCw, false),
        };
    }

    private ChangeRow RowOf(SyncChange change)
    {
        var name = change.Path[(change.Path.LastIndexOf('/') + 1)..];
        var folder = change.Path.Length > name.Length ? change.Path[..^(name.Length + 1)] : string.Empty;
        var (icon, text) = change.Action switch
        {
            SyncAction.Upload or SyncAction.CreateRemoteFolder => (IconKind.ArrowUp, "change.sent"),
            SyncAction.Download or SyncAction.CreateLocalFolder => (IconKind.ArrowDown, "change.received"),
            SyncAction.MoveRemote => (IconKind.Check, "change.renamed"),
            SyncAction.DeleteLocal or SyncAction.DeleteRemote => (IconKind.Trash, "change.trashed"),
            _ => (IconKind.Activity, "change.setAside"),
        };
        var kind = change.Action is SyncAction.CreateRemoteFolder or SyncAction.CreateLocalFolder ? IconKind.Folder : IconCatalog.OfFile(name);
        return new ChangeRow(name, folder, kind, icon, UserText.Of(text), Moment(change.At));
    }

    // The time for today, and the day before that.
    private string Moment(DateTimeOffset at)
    {
        var (local, today) = (TimeZoneInfo.ConvertTime(at, _clock.LocalTimeZone), _clock.GetLocalNow().Date);
        return local.ToString(local.Date == today ? "t" : "d MMM", CultureInfo.CurrentCulture);
    }
}
