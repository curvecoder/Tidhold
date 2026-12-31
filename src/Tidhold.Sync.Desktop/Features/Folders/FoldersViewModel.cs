using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>A linked folder.</summary>
/// <param name="Link">Name of the link.</param>
/// <param name="Name">Name of the folder, or of the files followed alone.</param>
/// <param name="Folder">Where it is on the computer.</param>
/// <param name="Remote">What it goes with in Tidhold.</param>
/// <param name="Activity">What it does now.</param>
/// <param name="Icon">Icon of its kind.</param>
/// <param name="IsPaused">Whether the user paused it.</param>
/// <param name="CanRemove">Whether it may be removed. The last one goes with the account, in the settings.</param>
/// <param name="Page">The page, whose commands the menu of the row runs.</param>
public sealed record FolderRow(string Link, string Name, string Folder, string Remote, FolderActivity Activity, IconKind Icon, bool IsPaused, bool CanRemove, FoldersViewModel Page)
{
    /// <summary>Name of the menu for a screen reader.</summary>
    public string Actions => UserText.Of("folders.actions", Name);
}

/// <summary>The linked folders: which ones, how they are, and how to add, change or remove one.</summary>
public sealed partial class FoldersViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly Dictionary<string, FolderActivity> _activities = new(StringComparer.Ordinal);

    internal FoldersViewModel(ISyncHost host, IDesk desk)
    {
        (_host, _desk) = (host, desk);
        Show();
    }

    [ObservableProperty]
    public partial IReadOnlyList<FolderRow> Rows { get; private set; } = [];

    /// <summary>The link being added or changed, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsList))]
    public partial FolderEditorViewModel? Editor { get; private set; }

    public bool IsList => Editor is null;

    /// <summary>The link the user is asked about before it is removed, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming), nameof(Question))]
    public partial FolderRow? Removing { get; private set; }

    public bool IsConfirming => Removing is not null;

    public string Question => UserText.Of("folders.confirm", Removing?.Name ?? string.Empty);

    /// <summary>The question about what Tidhold still holds of what was just left out, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLeftover))]
    public partial LeftoverViewModel? Leftover { get; private set; }

    public bool HasLeftover => Leftover is not null;

    /// <summary>The folder that has the name of another computer, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTaken), nameof(TakenText))]
    public partial FolderRow? Taken { get; private set; }

    public bool HasTaken => Taken is not null;

    public string TakenText => UserText.Of("folders.taken", Taken?.Folder ?? string.Empty);

    /// <summary>The folder of which another computer leaves out something else since the user last looked, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOffer))]
    public partial FolderRow? Offered { get; private set; }

    public bool HasOffer => Offered is not null;

    [ObservableProperty]
    public partial string OfferText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    internal void Show()
    {
        var rows = _host.Links.Select(RowOf).ToList();
        if (rows.Count == 0)
        {
            (Editor, Removing, Leftover, Notice) = (null, null, null, string.Empty);
        }

        // The same rows keep their place: replaced at each round, a button would vanish under the pointer.
        if (!rows.SequenceEqual(Rows))
        {
            Rows = rows;
        }

        Taken = Rows.FirstOrDefault(row => _host.Links.Any(link => link.Status?.State == SyncState.FolderOfAnother && string.Equals(link.Name, row.Link, StringComparison.Ordinal)));
        ShowOffer();
        ShowProgress();
    }

    private void ShowOffer()
    {
        var link = _host.Links.FirstOrDefault(link => link.Offers.Count > 0);
        Offered = link is null ? null : Rows.FirstOrDefault(row => string.Equals(row.Link, link.Name, StringComparison.Ordinal));
        OfferText = link is null ? string.Empty : UserText.Of("folders.offer", Offered?.Name ?? string.Empty, string.Join(" ", link.Offers.Select(offer => new OtherChoicesRow(offer).Text)));
    }

    internal void ShowProgress()
    {
        foreach (var link in _host.Links)
        {
            ActivityOf(link).Show(link);
        }
    }

    private FolderActivity ActivityOf(ISyncLink link)
    {
        if (!_activities.TryGetValue(link.Name, out var activity))
        {
            _activities[link.Name] = activity = new FolderActivity();
        }

        return activity;
    }

    [RelayCommand]
    private async Task AddFolderAsync()
    {
        if (await _desk.PickFolderAsync(UserText.Of("signIn.chooseFolder")).ConfigureAwait(true) is { } folder)
        {
            await EditAsync(link: null, folder, []).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task AddFileAsync()
    {
        if (await _desk.PickFileAsync(UserText.Of("folders.chooseFile")).ConfigureAwait(true) is { } file && Path.GetDirectoryName(file) is { } folder)
        {
            await EditAsync(link: null, folder, [Path.GetFileName(file)]).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private Task ChangeAsync(FolderRow row) => Find(row) is { } link ? EditAsync(link, link.Profile.Folder, link.Profile.Files) : Task.CompletedTask;

    [RelayCommand]
    private Task PauseOrResumeAsync(FolderRow row) => row.IsPaused ? _host.ResumeAsync(row.Link) : _host.PauseAsync(row.Link);

    [RelayCommand]
    private Task OpenAsync(FolderRow row) => _desk.OpenFolderAsync(row.Folder);

    [RelayCommand]
    private Task TakeBackAsync() => Taken is { } row ? _host.TakeFolderBackAsync(row.Link) : Task.CompletedTask;

    [RelayCommand]
    private Task SeeOfferAsync() => Offered is { } row ? ChangeAsync(row) : Task.CompletedTask;

    [RelayCommand]
    private Task IgnoreOfferAsync() =>
        Offered is { } row && Find(row) is { Offers: { Count: > 0 } offers } ? _host.KeepChoicesAsync(row.Link, offers.Max(offer => offer.ChangedAt), hasSame: null) : Task.CompletedTask;

    [RelayCommand]
    private void AskToRemove(FolderRow row) => (Removing, Notice) = (row, string.Empty);

    [RelayCommand]
    private void Keep() => Removing = null;

    [RelayCommand]
    private async Task RemoveAsync()
    {
        if (Removing is not { } row)
        {
            return;
        }

        Removing = null;
        try
        {
            Notice = await _host.RemoveAsync(row.Link).ConfigureAwait(true) is { } problem ? ProblemText.Of(problem) : UserText.Of("folders.removed", row.Name);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Notice = ProblemText.Of(exception);
        }
    }

    private ISyncLink? Find(FolderRow row) => _host.Links.FirstOrDefault(link => string.Equals(link.Name, row.Link, StringComparison.Ordinal));

    private Task EditAsync(ISyncLink? link, string folder, IReadOnlyList<string> files)
    {
        (Notice, Removing) = (string.Empty, null);
        Editor = new FolderEditorViewModel(_host, _desk, link, folder, files, () => Editor = null) { OnSaved = AskAboutLeftover };
        return Editor.ReadAsync();
    }

    // Nothing goes by itself: the user may have left the files out to have them in Tidhold only.
    private void AskAboutLeftover(string link, LeftOutEntries found)
    {
        if (found.Files > 0)
        {
            Leftover = new LeftoverViewModel(_host, link, found, told => (Leftover, Notice) = (null, told));
        }
    }

    private FolderRow RowOf(ISyncLink link)
    {
        var profile = link.Profile;
        var isFile = profile.Files.Count > 0;
        return new FolderRow(
            link.Name,
            isFile ? string.Join(", ", profile.Files) : AllLinks.LabelOf(profile),
            profile.Folder,
            link.Status is { IsReadOnly: true } ? UserText.Of("folders.readOnly", RemoteOf(profile)) : RemoteOf(profile),
            ActivityOf(link),
            isFile ? IconCatalog.OfFile(profile.Files[0]) : IconKind.Folder,
            link.IsPaused,
            _host.Links.Count > 1,
            this);
    }

    private static string RemoteOf(SyncProfile profile)
    {
        if (profile.Share is not null)
        {
            return UserText.Of("folders.withShare", string.Join(" / ", profile.RemoteFolder.Split('/', StringSplitOptions.RemoveEmptyEntries).Prepend(profile.ShareLabel)));
        }

        if (profile.RemoteFolder.Length > 0)
        {
            return UserText.Of("folders.with", profile.RemoteFolder.Replace("/", " / ", StringComparison.Ordinal));
        }

        return UserText.Of(profile.Files.Count > 0 ? "folders.withTop" : "folders.withAll");
    }
}
