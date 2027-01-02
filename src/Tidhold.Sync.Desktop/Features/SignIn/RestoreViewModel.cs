using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.SignIn;

/// <summary>Finds the folders and settings of a computer again, as after it was installed anew (ADR 0082).</summary>
public sealed partial class RestoreViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly Func<(string Server, string UserName, string Password)> _readAccount;
    private readonly Action _onContinued;
    private SavedSettings? _taken;

    // The one whose computers are shown: the fields may say something else by now.
    private (string Server, string UserName, string Password) _account;

    internal RestoreViewModel(ISyncHost host, IDesk desk, Func<(string Server, string UserName, string Password)> readAccount, Action onContinued)
    {
        (_host, _desk, _readAccount, _onContinued) = (host, desk, readAccount, onContinued);
    }

    /// <summary>Whether the computers are shown instead of the folder to link.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SavedComputerRow> Computers { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial SavedComputerRow? Selected { get; set; }

    public bool HasSelected => Selected is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial IReadOnlyList<RestoredFolderRow> Folders { get; private set; } = [];

    /// <summary>Whether the settings of that computer are taken too.</summary>
    [ObservableProperty]
    public partial bool TakesSettings { get; set; } = true;

    /// <summary>The settings that matter most for the files: how many deletions go without asking.</summary>
    [ObservableProperty]
    public partial string SettingsDetail { get; private set; } = string.Empty;

    /// <summary>Whether the user is asked to confirm that Tidhold is to forget the computer.</summary>
    [ObservableProperty]
    public partial bool IsConfirming { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; private set; } = string.Empty;

    public bool HasProblem => Problem.Length > 0;

    /// <summary>The folders that could not be linked, each with its reason.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLeft))]
    public partial IReadOnlyList<string> Left { get; private set; } = [];

    public bool HasLeft => Left.Count > 0;

    /// <summary>Whether some folders are linked and the user is still to read about the others. The window waits for that.</summary>
    [ObservableProperty]
    public partial bool IsTelling { get; private set; }

    /// <summary>Whether Tidhold is forgetting a computer, which may close the list.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand), nameof(CloseCommand))]
    public partial bool IsForgetting { get; private set; }

    private bool CanClose => !IsForgetting;

    private bool CanSearch => _readAccount() is { Server.Length: > 0, UserName.Length: > 0, Password.Length: > 0 };

    private bool CanRestore => HasSelected && !IsForgetting && Folders.Any(row => row.IsTaken) && Folders.All(row => !row.IsTaken || !string.IsNullOrWhiteSpace(row.Folder));

    internal void ShowAccount() => SearchCommand.NotifyCanExecuteChanged();

    partial void OnSelectedChanged(SavedComputerRow? value)
    {
        (IsConfirming, Left, Problem) = (false, [], string.Empty);
        Folders = value is null ? [] : [.. value.Computer.Folders.Select(folder => new RestoredFolderRow(folder, value.Name, _desk, RestoreCommand.NotifyCanExecuteChanged))];
        var settings = value?.Computer.Settings ?? new SavedSettings();
        SettingsDetail = UserText.Of("restore.settingsDetail", settings.ReadMaximumDeletions() ?? _host.Settings.MaximumDeletions, settings.ReadMaximumDeletedPercent() ?? _host.Settings.MaximumDeletedPercent);
    }

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync(CancellationToken cancellationToken)
    {
        Problem = string.Empty;
        try
        {
            var account = _readAccount();
            var (server, userName, password) = account;
            var (computers, problem) = await _host.ReadComputersAsync(server, userName, password, cancellationToken).ConfigureAwait(true);
            _account = account;
            Computers = [.. (computers ?? []).Select(computer => new SavedComputerRow(computer))];
            Selected = Computers.Count > 0 ? Computers[0] : null;
            IsOpen = Computers.Count > 0;
            Problem = (IsOpen, problem, computers) switch
            {
                (true, _, _) => string.Empty,
                (_, { } wrong, _) => ProblemText.Of(wrong),
                (_, _, null) => UserText.Of("restore.unknown"),
                _ => UserText.Of("restore.none"),
            };
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Problem = ProblemText.Of(exception);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task RestoreAsync(CancellationToken cancellationToken)
    {
        if (Selected is not { } selected)
        {
            return;
        }

        (Problem, Left) = (string.Empty, []);
        var folders = Folders.Where(row => row.IsTaken).Select(row => row.Saved with { Folder = row.Folder.Trim() }).ToList();
        var leftAside = Folders.Where(row => !row.IsTaken).Select(row => row.Saved).ToList();
        _taken = TakesSettings ? selected.Computer.Settings : null;

        // Set before the links appear: the window would leave this page as soon as there is one.
        IsTelling = true;
        try
        {
            var (server, userName, password) = _account;
            var (problem, left) = await _host.RestoreAsync(server, userName, password, folders, _taken, cancellationToken, leftAside).ConfigureAwait(true);
            Problem = problem is null ? string.Empty : ProblemText.Of(problem);
            Left = [.. left.Select(Describe)];
            IsTelling = problem is null && left.Count > 0 && _host.Profile is not null;
            if (problem is null && left.Count == 0)
            {
                Continue();
            }
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // With a folder linked, the list is a dead end: the account is taken. The user reads why, then goes on.
            (Problem, IsTelling) = (ProblemText.Of(exception), _host.Profile is not null);
        }
        catch (OperationCanceledException)
        {
            // What was linked before stays, and the window shows it.
            IsTelling = false;
            if (_host.Profile is not null)
            {
                Continue();
            }

            throw;
        }
    }

    [RelayCommand]
    private void Continue()
    {
        (IsTelling, IsOpen) = (false, false);
        _onContinued();
        if (_taken is { Language: { } language } && !string.IsNullOrEmpty(language) && string.Equals(language, _host.Settings.Language, StringComparison.OrdinalIgnoreCase))
        {
            // Last: the window is made again in that language.
            _desk.ShowIn(language);
        }
    }

    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close() => (IsOpen, Selected, Computers, _account) = (false, null, [], default);

    [RelayCommand]
    private void AskToForget() => IsConfirming = true;

    [RelayCommand]
    private void Keep() => IsConfirming = false;

    [RelayCommand]
    private async Task ForgetAsync(CancellationToken cancellationToken)
    {
        IsConfirming = false;
        if (Selected is not { } selected)
        {
            return;
        }

        IsForgetting = true;
        try
        {
            var (server, userName, password) = _account;
            await _host.ForgetComputerAsync(server, userName, password, selected.Computer.Id, cancellationToken).ConfigureAwait(true);
            Computers = [.. Computers.Where(row => row != selected)];
            Selected = Computers.Count > 0 ? Computers[0] : null;
            IsOpen = Computers.Count > 0;
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Problem = ProblemText.Of(exception);
        }
        finally
        {
            IsForgetting = false;
        }
    }

    private static string Describe(NotRestored left) =>
        UserText.Of("restore.reason", left.Folder, left switch
        {
            { Problem: { } problem } => ProblemText.Of(problem),
            { Failure: { } failure } => ProblemText.Of(failure),
            _ => string.Empty,
        });
}
