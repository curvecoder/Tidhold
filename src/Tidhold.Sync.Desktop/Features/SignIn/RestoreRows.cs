using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.SignIn;

/// <summary>A computer Tidhold keeps.</summary>
public sealed class SavedComputerRow
{
    internal SavedComputerRow(SavedComputer computer)
    {
        Computer = computer;
        Detail = UserText.Of("restore.seen", computer.Folders.Count, computer.SeenAt.LocalDateTime);
    }

    internal SavedComputer Computer { get; }

    public string Name => Computer.Name;

    public string Detail { get; }
}

/// <summary>A folder of that computer, and where to put it on this one.</summary>
public sealed partial class RestoredFolderRow : ObservableObject
{
    private readonly IDesk _desk;
    private readonly Action _onChange;

    internal RestoredFolderRow(SavedFolder saved, string computer, IDesk desk, Action onChange)
    {
        (Saved, _desk, _onChange) = (saved, desk, onChange);
        var (folder, remote) = (saved.Folder ?? string.Empty, saved.RemoteFolder ?? string.Empty);

        // Another system writes its paths otherwise: the user chooses a folder here.
        Folder = Path.IsPathFullyQualified(folder) ? folder : string.Empty;
        Was = Folder.Length > 0 ? string.Empty : UserText.Of("restore.wasAt", computer, folder);
        Title = (saved.Share, remote) switch
        {
            (null, "") => UserText.Of("restore.allFiles"),
            (null, _) => remote,
            (_, "") => saved.ShareLabel ?? string.Empty,
            _ => $"{saved.ShareLabel}/{remote}",
        };
        var excluded = new ComputerChoices(Guid.Empty, computer, IsCommon: false, default, saved.Excluded ?? [], saved.Filters ?? []);
        var parts = new[] { string.Join(", ", saved.Files ?? []), excluded.IsEmpty ? string.Empty : UserText.Of("restore.excluded", OtherChoicesRow.CountOf(excluded)) };
        Detail = string.Join(". ", parts.Where(part => part.Length > 0));
    }

    internal SavedFolder Saved { get; }

    /// <summary>The folder of Tidhold.</summary>
    public string Title { get; }

    /// <summary>The only files, and how much is left out, or empty.</summary>
    public string Detail { get; }

    public bool HasDetail => Detail.Length > 0;

    /// <summary>Where it was on a computer with another system, or empty.</summary>
    public string Was { get; }

    public bool HasWas => Was.Length > 0;

    [ObservableProperty]
    public partial bool IsTaken { get; set; } = true;

    [ObservableProperty]
    public partial string Folder { get; set; }

    partial void OnIsTakenChanged(bool value) => _onChange();

    partial void OnFolderChanged(string value) => _onChange?.Invoke();

    [RelayCommand]
    private async Task BrowseAsync() => Folder = await _desk.PickFolderAsync(UserText.Of("signIn.chooseFolder")).ConfigureAwait(true) ?? Folder;
}
