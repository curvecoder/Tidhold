using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
    private readonly ReviewViewModel _review;
    private readonly SettingsViewModel _settings;
    private readonly SignInViewModel _signIn;
    private readonly PageLink _reviewLink;

    internal ShellViewModel(ISyncHost host, IDesk desk, TimeProvider clock)
    {
        _host = host;
        _review = new ReviewViewModel(host, desk);
        _reviewLink = new PageLink(IconKind.Activity, UserText.Of("nav.review"), _review);
        _overview = new OverviewViewModel(host, desk, clock, () => Selected = _reviewLink);
        _settings = new SettingsViewModel(host, desk);
        _signIn = new SignInViewModel(host, desk);
        Pages =
        [
            new PageLink(IconKind.Upload, UserText.Of("nav.sync"), _overview),
            _reviewLink,
            new PageLink(IconKind.Settings, UserText.Of("nav.settings"), _settings),
        ];
        Selected = Pages[0];
        Show();
    }

    public IReadOnlyList<PageLink> Pages { get; }

    public bool IsLinked => _host.Profile is not null;

    public string ServerName => _host.Profile?.Server.Host ?? string.Empty;

    /// <summary>Whether the server answered the last time.</summary>
    public bool IsConnected => !_overview.IsTrouble && !_host.IsPaused;

    /// <summary>The page shown. A list box may clear it for a moment.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Page))]
    public partial PageLink? Selected { get; set; }

    public ObservableObject? Page => IsLinked ? Selected?.Page : _signIn;

    /// <summary>The state in one line, for the icon near the clock.</summary>
    public string Summary => _overview.Progress is { } progress ? $"Tidhold Sync\n{progress.Files}" : $"Tidhold Sync\n{_overview.State}";

    public bool IsPaused => _host.IsPaused;

    internal void Show()
    {
        _review.Show();
        _reviewLink.Count = _review.Count;
        _overview.Show(_review.Count);
        _settings.Show();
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
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>Goes back to a page after the window was made again in another language.</summary>
    internal void Select(int index) => Selected = Pages[Math.Clamp(index, 0, Pages.Count - 1)];

    [RelayCommand]
    private Task OpenFolderAsync() => _overview.OpenFolderCommand.ExecuteAsync(null);

    [RelayCommand]
    private Task PauseOrResumeAsync() => _host.IsPaused ? _host.ResumeAsync() : _host.PauseAsync();
}
