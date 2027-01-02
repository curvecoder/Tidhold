using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Settings;

/// <summary>A language of the interface.</summary>
/// <param name="Code">Code of the language, or empty for the one of the system.</param>
/// <param name="Name">Its name in that language.</param>
public sealed record LanguageChoice(string Code, string Name);

/// <summary>The account, and how the application behaves on this computer.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly IAppUpdates _updates;

    // The limits shown last: what the user is typing stays as long as they are the same.
    private (int Deletions, int Percent) _shownLimits;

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
        MaximumDeletions = host.Settings.MaximumDeletions.ToString(CultureInfo.InvariantCulture);
        MaximumDeletedPercent = host.Settings.MaximumDeletedPercent.ToString(CultureInfo.InvariantCulture);
        _shownLimits = (host.Settings.MaximumDeletions, host.Settings.MaximumDeletedPercent);
        Show();
    }

    [ObservableProperty]
    public partial string Server { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Account { get; private set; } = string.Empty;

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

    /// <summary>Deletions at once above which the user is asked, as typed.</summary>
    [ObservableProperty]
    public partial string MaximumDeletions { get; set; }

    /// <summary>The same as a share of a folder, in percent.</summary>
    [ObservableProperty]
    public partial string MaximumDeletedPercent { get; set; }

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

    public bool StartsWithSession
    {
        get => _desk.StartsWithSession;
        set
        {
            _desk.StartsWithSession = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Whether the graphics card draws the window, from the next start.</summary>
    [ObservableProperty]
    public partial bool UsesGraphicsCard { get; set; }

    /// <summary>Whether Tidhold keeps the folders and settings of this computer.</summary>
    [ObservableProperty]
    public partial bool KeepsComputer { get; set; }

    /// <summary>When it last did, or that it could not. Empty before the first try.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaved))]
    public partial string Saved { get; private set; } = string.Empty;

    public bool HasSaved => Saved.Length > 0;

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
        var limits = (_host.Settings.MaximumDeletions, _host.Settings.MaximumDeletedPercent);
        if (limits != _shownLimits)
        {
            _shownLimits = limits;
            (MaximumDeletions, MaximumDeletedPercent) = (limits.MaximumDeletions.ToString(CultureInfo.InvariantCulture), limits.MaximumDeletedPercent.ToString(CultureInfo.InvariantCulture));
        }

        if (!UseGraphicsCardCommand.IsRunning)
        {
            UsesGraphicsCard = _host.Settings.UseGraphicsCard;
        }

        if (!KeepComputerCommand.IsRunning)
        {
            KeepsComputer = _host.Settings.KeepComputerInTidhold;
        }

        Saved = (_host.Settings.KeepComputerInTidhold, _host.IsSaved, _host.SavedAt) switch
        {
            (true, false, _) => UserText.Of("settings.notSaved"),
            (false, false, _) => UserText.Of("settings.notForgotten"),
            (true, true, { } at) => UserText.Of("settings.savedAt", at.LocalDateTime),
            _ => string.Empty,
        };

        if (_host.Profile is { } profile)
        {
            (Server, Account) = (profile.Server.Host, profile.UserName);
        }
    }

    partial void OnUsesGraphicsCardChanged(bool value)
    {
        if (value != _host.Settings.UseGraphicsCard)
        {
            UseGraphicsCardCommand.Execute(value);
        }
    }

    partial void OnKeepsComputerChanged(bool value)
    {
        if (value != _host.Settings.KeepComputerInTidhold)
        {
            KeepComputerCommand.Execute(value);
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
    private async Task UseGraphicsCardAsync(bool isUsed)
    {
        // A failure told while the box still gives its new value would leave it as it was clicked.
        await Task.Yield();
        await TryAsync(async () =>
        {
            await _host.UseGraphicsCardAsync(isUsed).ConfigureAwait(true);
            return null;
        }, "settings.savedForNextStart").ConfigureAwait(true);

        // The box shows what was kept, also when the file could not be written.
        UsesGraphicsCard = _host.Settings.UseGraphicsCard;
    }

    [RelayCommand]
    private async Task KeepComputerAsync(bool isKept)
    {
        // As for the graphics card: the box must not stay on a value that was not kept.
        await Task.Yield();
        await TryAsync(async () =>
        {
            await _host.KeepComputerAsync(isKept).ConfigureAwait(true);
            return null;
        }, "settings.saved").ConfigureAwait(true);
        KeepsComputer = _host.Settings.KeepComputerInTidhold;
    }

    [RelayCommand(CanExecute = nameof(HasPassword))]
    private Task ChangePasswordAsync(CancellationToken cancellationToken) => TryAsync(async () =>
    {
        var problem = await _host.ChangePasswordAsync(Password.Trim(), cancellationToken).ConfigureAwait(true);
        Password = string.Empty;
        return problem;
    }, "settings.passwordChanged");

    [RelayCommand]
    private Task LimitDeletionsAsync()
    {
        if (!TryRead(MaximumDeletions, int.MaxValue, out var maximum) || !TryRead(MaximumDeletedPercent, 100, out var percent))
        {
            Notice = UserText.Of("settings.deletionsWrong");
            return Task.CompletedTask;
        }

        return TryAsync(() => _host.LimitDeletionsAsync(maximum, percent), "settings.saved");
    }

    private static bool TryRead(string typed, int most, out int number) =>
        int.TryParse(typed.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number) && number >= 1 && number <= most;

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
