using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Settings;

/// <summary>A folder of the server, synchronised or left out.</summary>
public sealed partial class FolderChoice(string name, bool isSynchronised) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IsSynchronised { get; set; } = isSynchronised;
}

/// <summary>A language of the interface.</summary>
/// <param name="Code">Code of the language, or empty for the one of the system.</param>
/// <param name="Name">Its name in that language.</param>
public sealed record LanguageChoice(string Code, string Name);

/// <summary>The link, the folders, and how the application behaves on this computer.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly IAppUpdates _updates;

    internal SettingsViewModel(ISyncHost host, IDesk desk, IAppUpdates updates)
    {
        _host = host;
        _desk = desk;
        _updates = updates;
        UpdateState = (updates.CanUpdate, host.Settings.CheckUpdates) switch
        {
            (false, _) => UserText.Of("settings.noUpdates"),
            (true, true) => UserText.Of("settings.updateDetail"),
            _ => string.Empty,
        };
        Languages = [new LanguageChoice(string.Empty, UserText.Of("settings.systemLanguage")), new LanguageChoice("en", "English"), new LanguageChoice("fr", "Français")];
        Language = Languages.FirstOrDefault(language => string.Equals(language.Code, host.Settings.Language, StringComparison.OrdinalIgnoreCase)) ?? Languages[0];
        Show();
    }

    [ObservableProperty]
    public partial string Server { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Account { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Folder { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string StateFolder { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangePasswordCommand))]
    public partial string Password { get; set; } = string.Empty;

    /// <summary>Result of the last change, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    /// <summary>Whether the user is asked to confirm that the link is to be forgotten.</summary>
    [ObservableProperty]
    public partial bool IsConfirming { get; private set; }

    [ObservableProperty]
    public partial LanguageChoice Language { get; set; }

    /// <summary>What the last search for an update found.</summary>
    [ObservableProperty]
    public partial string UpdateState { get; private set; }

    public string Version => _updates.Version;

    public bool HasUpdate => _updates.ReadyVersion is not null;

    public bool CanSearch => _updates.CanUpdate && !HasUpdate;

    public bool HasNotice => Notice.Length > 0;

    public IReadOnlyList<LanguageChoice> Languages { get; }

    public ObservableCollection<FolderChoice> Folders { get; } = [];

    public bool HasFolders => Folders.Count > 0;

    public bool StartsWithSession
    {
        get => _desk.StartsWithSession;
        set
        {
            _desk.StartsWithSession = value;
            OnPropertyChanged();
        }
    }

    private bool HasPassword => !string.IsNullOrWhiteSpace(Password);

    internal void ShowUpdate()
    {
        UpdateState = _updates switch
        {
            { HasFailed: true } => UserText.Of("settings.installFailed"),
            { ReadyVersion: { } version } => UserText.Of("settings.updateReady", version),
            _ => UpdateState,
        };
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(CanSearch));
    }

    internal void Show()
    {
        StateFolder = _host.StateFolder;
        if (_host.Profile is not { } profile)
        {
            Folders.Clear();
            return;
        }

        (Server, Account, Folder) = (profile.Server.Host, profile.UserName, profile.Folder);

        // Choices the user is making are not taken away by a round that ends.
        var names = _host.TopFolders.Union(profile.ExcludedFolders, StringComparer.Ordinal).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (!names.SequenceEqual(Folders.Select(folder => folder.Name), StringComparer.Ordinal))
        {
            var chosen = Folders.ToDictionary(folder => folder.Name, folder => folder.IsSynchronised, StringComparer.Ordinal);
            Folders.Clear();
            names.ForEach(name => Folders.Add(new FolderChoice(name, chosen.TryGetValue(name, out var isKept) ? isKept : !profile.ExcludedFolders.Contains(name, StringComparer.Ordinal))));
            OnPropertyChanged(nameof(HasFolders));
        }
    }

    partial void OnLanguageChanged(LanguageChoice value)
    {
        if (!string.Equals(value.Code, _host.Settings.Language, StringComparison.OrdinalIgnoreCase))
        {
            ChooseLanguageCommand.Execute(value.Code);
        }
    }

    [RelayCommand]
    private Task ChooseLanguageAsync(string code) => TryAsync(async () =>
    {
        await _host.ChooseLanguageAsync(code).ConfigureAwait(true);
        _desk.ShowIn(code);
        return null;
    }, "settings.saved");

    [RelayCommand]
    private Task SaveFoldersAsync() => TryAsync(async () =>
    {
        await _host.ExcludeAsync([.. Folders.Where(folder => !folder.IsSynchronised).Select(folder => folder.Name)]).ConfigureAwait(true);
        return null;
    }, "settings.saved");

    [RelayCommand(CanExecute = nameof(HasPassword))]
    private Task ChangePasswordAsync(CancellationToken cancellationToken) => TryAsync(async () =>
    {
        var problem = await _host.ChangePasswordAsync(Password.Trim(), cancellationToken).ConfigureAwait(true);
        Password = string.Empty;
        return problem;
    }, "settings.passwordChanged");

    [RelayCommand]
    private async Task MoveStateAsync(CancellationToken cancellationToken)
    {
        if (await _desk.PickFolderAsync(UserText.Of("settings.chooseStateFolder")).ConfigureAwait(true) is { } folder)
        {
            await TryAsync(() => _host.MoveStateAsync(folder, cancellationToken), "settings.stateMoved").ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private void AskToDisconnect() => IsConfirming = true;

    [RelayCommand]
    private void KeepLink() => IsConfirming = false;

    [RelayCommand]
    private Task DisconnectAsync()
    {
        IsConfirming = false;
        return TryAsync(_host.DisconnectAsync, "settings.disconnected");
    }

    [RelayCommand]
    private async Task CheckUpdateAsync(CancellationToken cancellationToken)
    {
        UpdateState = UserText.Of("settings.searching");
        var isDone = await _updates.CheckAsync(cancellationToken).ConfigureAwait(true);
        UpdateState = UserText.Of(isDone ? "settings.upToDate" : "settings.updateFailed");
        ShowUpdate();
    }

    [RelayCommand]
    private async Task InstallUpdateAsync(CancellationToken cancellationToken)
    {
        await _updates.InstallAsync(cancellationToken).ConfigureAwait(true);
        ShowUpdate();
    }

    [RelayCommand]
    private void Quit() => _desk.Quit();

    private async Task TryAsync(Func<Task<LinkProblem?>> change, string done)
    {
        Notice = string.Empty;
        try
        {
            Notice = await change().ConfigureAwait(true) is { } problem ? ProblemText.Of(problem) : UserText.Of(done);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Notice = ProblemText.Of(exception);
        }
    }
}
