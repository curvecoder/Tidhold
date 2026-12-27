using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.SignIn;

/// <summary>Links a folder of this computer to an account.</summary>
public sealed partial class SignInViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;

    internal SignInViewModel(ISyncHost host, IDesk desk)
    {
        _host = host;
        _desk = desk;
        Folder = Path.Combine(desk.HomeFolder, "Tidhold");
    }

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

    /// <summary>Why the last try failed, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; set; } = string.Empty;

    public bool HasProblem => Problem.Length > 0;

    private bool CanConnect => new[] { Server, UserName, Password, Folder }.All(value => !string.IsNullOrWhiteSpace(value));

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        Problem = string.Empty;
        try
        {
            var problem = await _host.ConnectAsync(Server.Trim(), UserName.Trim(), Folder.Trim(), Password.Trim(), cancellationToken, RemoteFolder.Trim()).ConfigureAwait(true);
            Problem = problem is null ? string.Empty : ProblemText.Of(problem);
            Password = problem is null ? string.Empty : Password;
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Problem = ProblemText.Of(exception);
        }
    }

    [RelayCommand]
    private async Task BrowseAsync() => Folder = await _desk.PickFolderAsync(UserText.Of("signIn.chooseFolder")).ConfigureAwait(true) ?? Folder;
}
