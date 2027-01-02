using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Features.Overview;
using Tidhold.Sync.Desktop.Features.Review;
using Tidhold.Sync.Desktop.Features.Settings;
using Tidhold.Sync.Desktop.Features.SignIn;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;

namespace Tidhold.Sync.Desktop.Shell;

/// <summary>A page of the side bar.</summary>
public sealed partial class PageLink(IconKind icon, string label, ObservableObject page) : ObservableObject
{
    public IconKind Icon { get; } = icon;

    public string Label { get; } = label;

    public ObservableObject Page { get; } = page;

    /// <summary>What waits for the user there.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount))]
    public partial int Count { get; set; }

    public bool HasCount => Count > 0;
}

/// <summary>The window: the side bar and the page shown, or the sign-in before there is a link.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly OverviewViewModel _overview;
    private readonly FoldersViewModel _folders;
    private readonly ReviewViewModel _review;
    private readonly SettingsViewModel _settings;
    private readonly SignInViewModel _signIn;
    private readonly PageLink _reviewLink;
    private readonly IAppUpdates _updates;

    internal ShellViewModel(ISyncHost host, IDesk desk, IAppUpdates updates, TimeProvider clock)
    {
        _updates = updates;
        _host = host;
        _review = new ReviewViewModel(host, desk);
        _reviewLink = new PageLink(IconKind.Activity, UserText.Of("nav.review"), _review);
        _overview = new OverviewViewModel(host, desk, clock, () => Selected = _reviewLink);
        _folders = new FoldersViewModel(host, desk);
        _settings = new SettingsViewModel(host, desk, updates);
        _signIn = new SignInViewModel(host, desk, Show);
        Pages =
        [
            new PageLink(IconKind.Upload, UserText.Of("nav.sync"), _overview),
            new PageLink(IconKind.Folder, UserText.Of("nav.folders"), _folders),
            _reviewLink,
            new PageLink(IconKind.Settings, UserText.Of("nav.settings"), _settings),
        ];
        Selected = Pages[0];
        Show();
    }

    public IReadOnlyList<PageLink> Pages { get; }

    public bool IsLinked => _host.Profile is not null && !_signIn.Restore.IsTelling;

    public string ServerName => _host.Profile?.Server.Host ?? string.Empty;

    /// <summary>Whether a change waits for files to be in the trash, which the window explains.</summary>
    public bool IsWaitingForTrash => _host.IsWaitingForTrash;

    /// <summary>Whether the server answered the last time.</summary>
    public bool IsConnected => !_overview.IsTrouble && !IsPaused;

    /// <summary>The page shown. A list box may clear it for a moment.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Page))]
    public partial PageLink? Selected { get; set; }

    public ObservableObject? Page => IsLinked ? Selected?.Page : _signIn;

    /// <summary>The state in one line, for the icon near the clock.</summary>
    public string Summary => _overview.Progress is { } progress ? $"Tidhold Sync\n{progress.Files}" : $"Tidhold Sync\n{_overview.State}";

    public bool HasUpdate => _updates.ReadyVersion is not null;

    /// <summary>Whether the sign-in offers the update, as there is no side bar yet. It may be what repairs the sign-in.</summary>
    public bool HasUpdateBeforeLink => HasUpdate && !IsLinked;

    public bool HasFailedBeforeLink => HasUpdateBeforeLink && _updates.HasFailed;

    public string UpdateLabel => UserText.Of("nav.update", _updates.ReadyVersion ?? string.Empty);

    public bool IsPaused => _overview.IsPaused;

    internal void Show()
    {
        _review.Show();
        _reviewLink.Count = _review.Count;
        _overview.Show(_review.Count, _review.Choices);
        _folders.Show();
        _settings.Show();
        _settings.ShowUpdate();
        if (!IsLinked)
        {
            Selected = Pages[0];
            _signIn.Problem = _host.Failure ?? _signIn.Problem;
        }

        OnPropertyChanged(string.Empty);
    }

    internal void ShowProgress()
    {
        _overview.ShowProgress();
        _folders.ShowProgress();
        _review.ShowProgress();
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>Goes back to a page after the window was made again in another language.</summary>
    internal void Select(int index) => Selected = Pages[Math.Clamp(index, 0, Pages.Count - 1)];

    [RelayCommand]
    private Task OpenFolderAsync() => _overview.OpenFolderCommand.ExecuteAsync(null);

    [RelayCommand]
    private async Task InstallUpdateAsync(CancellationToken cancellationToken)
    {
        await _settings.InstallUpdateCommand.ExecuteAsync(null).WaitAsync(cancellationToken).ConfigureAwait(true);

        // Still here when it failed, and the settings say so. Before the link, the sign-in does.
        if (_updates.HasFailed)
        {
            Selected = Pages[^1];
            OnPropertyChanged(nameof(HasFailedBeforeLink));
        }
    }

    [RelayCommand]
    private void StopTrash() => _host.StopTrash();

    [RelayCommand]
    private Task PauseOrResumeAsync() => IsPaused ? _host.ResumeAsync() : _host.PauseAsync();
}
