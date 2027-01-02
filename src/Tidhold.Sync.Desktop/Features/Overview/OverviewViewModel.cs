using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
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
    public string Extension => Icon == IconKind.Folder ? string.Empty : System.IO.Path.GetExtension(Name).TrimStart('.');

    public bool HasExtension => Extension.Length > 0;

    public bool HasFolder => Folder.Length > 0;

    public string Path => HasFolder ? $"{Folder}/{Name}" : Name;
}

/// <summary>The first page: whether the files are up to date, what waits for the user, and the last changes.</summary>
public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly TimeProvider _clock;
    private readonly Action _review;
    private IReadOnlyList<SyncChange> _shown = [];
    private DateOnly _shownOn;
    private (string State, string Detail) _told = (string.Empty, string.Empty);

    /// <summary>Shows the synchronisation as it is.</summary>
    /// <param name="host">The synchronisation.</param>
    /// <param name="desk">Opens the folder.</param>
    /// <param name="clock">Tells a change of today from an older one.</param>
    /// <param name="review">Shows the page of what waits for the user.</param>
    internal OverviewViewModel(ISyncHost host, IDesk desk, TimeProvider clock, Action review)
    {
        (_host, _desk, _clock, _review) = (host, desk, clock, review);
        IsRecentShown = host.Settings.ShowRecentChanges;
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

    /// <summary>What becomes of it as long as the user does nothing.</summary>
    [ObservableProperty]
    public partial string AttentionDetail { get; private set; } = string.Empty;

    public bool NeedsAttention => Attention.Length > 0;

    [ObservableProperty]
    public partial string Folder { get; private set; } = string.Empty;

    public ObservableCollection<ChangeRow> Changes { get; } = [];

    public bool HasChanges => Changes.Count > 0;

    /// <summary>Whether the user wants to see the list of the recent changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecentAction), nameof(HasRecent))]
    public partial bool IsRecentShown { get; private set; }

    public string RecentAction => UserText.Of(IsRecentShown ? "overview.hideRecent" : "overview.showRecent");

    /// <summary>Whether there is a list to show or to bring back.</summary>
    public bool HasRecent => HasChanges || !IsRecentShown;

    private string FirstFolder => _host.Links.Count > 0 ? _host.Links[0].Profile.Folder : string.Empty;

    private bool CanSynchronise => !IsWorking && !IsPaused;

    /// <summary>Shows what the last round told.</summary>
    /// <param name="waiting">Number of things to look at.</param>
    /// <param name="choices">Number of those that wait for an answer.</param>
    internal void Show(int waiting, int choices = 0)
    {
        AttentionDetail = UserText.Of(choices > 0 ? "attention.detail" : "attention.leftAlone");
        var links = _host.Links;
        Folder = links.Count > 1 ? UserText.Of("overview.folders", links.Count) : FirstFolder;
        IsPaused = links.Count > 0 && links.All(link => link.IsPaused);
        IsWorking = links.Any(link => link.Status?.State == SyncState.Working);
        Attention = waiting switch
        {
            0 => string.Empty,
            1 => UserText.Of("attention.one"),
            _ => UserText.Of("attention.many", waiting),
        };
        (State, Detail, StateIcon, IsTrouble) = Describe(AllLinks.Leading(links), waiting);
        _told = (State, Detail);
        ShowProgress();
    }

    internal void ShowProgress()
    {
        ShowChanges();
        if (IsWorking && AllLinks.ReadMoving(_host.Links) is { Count: > 0 } moving)
        {
            Progress ??= new ProgressViewModel();
            Progress.Show(moving, isNamed: _host.Links.Count > 1);
        }
        else
        {
            Progress = null;
        }

        if (IsWorking && !IsTrouble)
        {
            (State, Detail) = DescribeWork();
        }
    }

    private (string State, string Detail) DescribeWork()
    {
        if (_host.Links.Max(link => link.WaitsUntil) is { } until)
        {
            return (UserText.Of("state.limited"), UserText.Of("state.limitedDetail", Moment(until)));
        }

        return (Progress is not { IsCopying: true } ? _told.State : UserText.Of("state.working"), _told.Detail);
    }

    // Only the new rows are made: making all of them for each small file froze the window.
    private void ShowChanges()
    {
        // Hidden, the list costs nothing at all.
        var changes = IsRecentShown ? AllLinks.ReadChanges(_host.Links, _host.Settings.RecentChanges) : [];
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().Date);
        if (today != _shownOn)
        {
            // The changes of yesterday tell their day, no longer their time.
            Changes.Clear();
            (_shown, _shownOn) = ([], today);
        }

        if (changes.SequenceEqual(_shown))
        {
            return;
        }

        var added = 0;
        while (added < changes.Count && !changes.Skip(added).SequenceEqual(_shown.Take(changes.Count - added)))
        {
            added++;
        }

        while (Changes.Count > changes.Count - added)
        {
            Changes.RemoveAt(Changes.Count - 1);
        }

        for (var index = 0; index < added; index++)
        {
            Changes.Insert(index, RowOf(changes[index]));
        }

        _shown = changes;
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(HasRecent));
    }

    [RelayCommand]
    private async Task ToggleRecentAsync()
    {
        IsRecentShown = !IsRecentShown;
        ShowChanges();
        try
        {
            await _host.ShowRecentChangesAsync(IsRecentShown).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // The page already shows what was asked. The choice is only forgotten at the next start, which is no trouble to tell.
        }
    }

    [RelayCommand(CanExecute = nameof(CanSynchronise))]
    private void Synchronise() => _host.Synchronise();

    [RelayCommand]
    private Task PauseAsync() => _host.PauseAsync();

    [RelayCommand]
    private Task ResumeAsync() => _host.ResumeAsync();

    [RelayCommand]
    private Task OpenFolderAsync() => _desk.OpenFolderAsync(FirstFolder);

    [RelayCommand]
    private void Review() => _review();

    // Of several folders, the one that needs the user the most is told, by its name.
    private (string State, string Detail, IconKind Icon, bool IsTrouble) Describe(ISyncLink? link, int waiting)
    {
        if (link is null)
        {
            return (UserText.Of("state.comparing"), string.Empty, IconKind.RefreshCw, false);
        }

        var state = LinkState.Of(link);
        var isDone = link.Status?.State is SyncState.UpToDate or SyncState.HasProblems;
        var done = UserText.Of(waiting > 0 ? "state.restUpToDate" : "state.upToDate");
        var seen = link.Status?.LastSuccess is { } last ? UserText.Of("state.checked", Moment(last)) : string.Empty;
        var detail = state.Detail.Length > 0 ? state.Detail : seen;
        var isNamed = _host.Links.Count > 1 && (state.IsTrouble || link is { Status.State: SyncState.NeedsAgreement, Answering: null });
        return (isDone ? done : state.Text, isNamed ? $"{link.Profile.Folder}\n{detail}" : detail, state.Icon, state.IsTrouble);
    }

    private ChangeRow RowOf(SyncChange change)
    {
        var name = change.Path[(change.Path.LastIndexOf('/') + 1)..];
        var folder = change.Path.Length > name.Length ? change.Path[..^(name.Length + 1)] : string.Empty;
        var (icon, text) = change.Action switch
        {
            SyncAction.Upload or SyncAction.CreateRemoteFolder => (IconKind.ArrowUp, "change.sent"),
            SyncAction.Download or SyncAction.CreateLocalFolder => (IconKind.ArrowDown, "change.received"),
            SyncAction.MoveRemote or SyncAction.MoveLocal => (IconKind.Check, "change.renamed"),
            SyncAction.Restore or SyncAction.MoveBack => (IconKind.ArrowDown, "change.restored"),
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
