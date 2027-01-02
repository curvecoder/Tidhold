using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.SignIn;

/// <summary>Links a folder of this computer to an account.</summary>
public sealed partial class SignInViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;

    // The account and the folder whose exclusions were shown: they are asked for once.
    private (string Server, string UserName, string RemoteFolder) _shown;

    internal SignInViewModel(ISyncHost host, IDesk desk, Action? onContinued = null)
    {
        _host = host;
        _desk = desk;
        Folder = Path.Combine(desk.HomeFolder, "Tidhold");
        Restore = new RestoreViewModel(host, desk, () => (Server.Trim(), UserName.Trim(), Password.Trim()), () =>
        {
            Password = string.Empty;
            onContinued?.Invoke();
        });
        Restore.SearchCommand.PropertyChanged += (_, _) => ConnectCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The way back for a computer that was linked before.</summary>
    public RestoreViewModel Restore { get; }

    partial void OnServerChanged(string value) => Restore?.ShowAccount();

    partial void OnUserNameChanged(string value) => Restore?.ShowAccount();

    partial void OnPasswordChanged(string value) => Restore?.ShowAccount();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial string Server { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial string UserName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial string Folder { get; set; }

    /// <summary>The only folder of Tidhold to follow, or empty for everything.</summary>
    [ObservableProperty]
    public partial string RemoteFolder { get; set; } = string.Empty;

    /// <summary>Whether the files of Tidhold replace those that differ in the folder, instead of keeping both.</summary>
    [ObservableProperty]
    public partial bool IsTidholdRight { get; set; }

    /// <summary>What the other computers of the account leave out, once the account answered.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOthers))]
    public partial IReadOnlyList<OtherChoicesRow> Others { get; private set; } = [];

    public bool HasOthers => Others.Count > 0;

    /// <summary>Why the last try failed, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; set; } = string.Empty;

    public bool HasProblem => Problem.Length > 0;

    // Not while the computers are read: their list would open behind the window.
    private bool CanConnect => !Restore.SearchCommand.IsRunning && new[] { Server, UserName, Password, Folder }.All(value => !string.IsNullOrWhiteSpace(value));

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        Problem = string.Empty;
        try
        {
            if (await AskAboutOthersAsync(cancellationToken).ConfigureAwait(true))
            {
                return;
            }

            var first = IsTidholdRight ? FirstComparison.ServerIsRight : FirstComparison.KeepsBoth;
            var taken = Others.Where(row => row.IsTaken).Select(row => row.Choices).ToList();
            var problem = await _host.ConnectAsync(Server.Trim(), UserName.Trim(), Folder.Trim(), Password.Trim(), cancellationToken, RemoteFolder.Trim(), first, taken).ConfigureAwait(true);
            Problem = problem is null ? string.Empty : ProblemText.Of(problem);
            Password = problem is null ? string.Empty : Password;
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Problem = ProblemText.Of(exception);
        }
    }

    // Before the first comparison, or the files the user leaves out elsewhere would already be on their way.
    private async Task<bool> AskAboutOthersAsync(CancellationToken cancellationToken)
    {
        var asked = (Server.Trim(), UserName.Trim(), RemoteFolder.Trim());
        if (asked == _shown)
        {
            return false;
        }

        Others = [];
        var known = await _host.ReadChoicesAsync(asked.Item1, asked.Item2, Password.Trim(), asked.Item3, cancellationToken).ConfigureAwait(true);
        _shown = asked;
        Others = [.. known.Select(choices => new OtherChoicesRow(choices))];
        return HasOthers;
    }

    [RelayCommand]
    private async Task BrowseAsync() => Folder = await _desk.PickFolderAsync(UserText.Of("signIn.chooseFolder")).ConfigureAwait(true) ?? Folder;
}
