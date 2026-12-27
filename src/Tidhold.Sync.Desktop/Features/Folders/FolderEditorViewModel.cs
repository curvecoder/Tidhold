using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>Adds a linked folder or file, or changes one.</summary>
public sealed partial class FolderEditorViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly Action _close;
    private readonly ISyncLink? _link;
    private readonly bool _mayTakeFile;
    private IReadOnlyList<string> _files;
    private RemoteTree? _content;

    /// <summary>Shows a link, or a new one.</summary>
    /// <param name="host">The synchronisation.</param>
    /// <param name="desk">Asks for a folder.</param>
    /// <param name="link">The link to change, or null to add one.</param>
    /// <param name="folder">Folder of the computer.</param>
    /// <param name="files">The only files of it, or none for all.</param>
    /// <param name="close">Goes back to the list.</param>
    internal FolderEditorViewModel(ISyncHost host, IDesk desk, ISyncLink? link, string folder, IReadOnlyList<string> files, Action close)
    {
        (_host, _desk, _link, _files, _close) = (host, desk, link, files, close);
        _mayTakeFile = link is null && files.Count == 0;
        Folder = folder;
        RemoteFolder = link?.Profile.RemoteFolder ?? (files.Count > 0 ? string.Empty : Path.GetFileName(folder));
        Title = (link, files) switch
        {
            (null, []) => UserText.Of("folders.addFolder"),
            (null, _) => UserText.Of("folders.addFile"),
            _ => files.Count > 0 ? string.Join(", ", files) : AllLinks.LabelOf(link.Profile),
        };
    }

    public string Title { get; }

    /// <summary>The files synchronised alone, or empty.</summary>
    public string Files => string.Join(", ", _files);

    public bool IsOfFiles => _files.Count > 0;

    /// <summary>Whether the folder of Tidhold may be chosen. The main folder holds everything.</summary>
    public bool CanChooseRemote => _link is null || _link.Profile.Main.Length > 0;

    public bool IsNew => _link is null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Folder { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string RemoteFolder { get; set; }

    /// <summary>What may be chosen in Tidhold.</summary>
    public string RemoteDetail => UserText.Of(_mayTakeFile ? "folders.remoteOrFile" : "folders.remoteDetail");

    /// <summary>What was clicked in the tree of Tidhold: a folder, or a file to synchronise alone.</summary>
    [ObservableProperty]
    public partial RemoteNode? ChosenRemote { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    /// <summary>Folders of Tidhold to choose from.</summary>
    public ObservableCollection<RemoteNode> RemoteFolders { get; } = [];

    public bool HasRemoteFolders => CanChooseRemote && RemoteFolders.Count > 0;

    /// <summary>What the link holds, to leave some of it out.</summary>
    public ObservableCollection<RemoteNode> Content { get; } = [];

    public bool HasContent => Content.Count > 0;

    private bool CanSave => !string.IsNullOrWhiteSpace(Folder) && (!string.IsNullOrWhiteSpace(RemoteFolder) || IsOfFiles || !CanChooseRemote);

    /// <summary>Reads the first level of both trees.</summary>
    internal async Task ReadAsync()
    {
        try
        {
            if (CanChooseRemote && _host.Links is [var main, ..])
            {
                var tree = new RemoteTree(_host, main.Name, string.Empty, [], Tell) { OnlyFolders = !_mayTakeFile };
                Fill(RemoteFolders, await tree.ReadAsync(string.Empty).ConfigureAwait(true));
                OnPropertyChanged(nameof(HasRemoteFolders));
            }
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Tell(exception);
        }

        await ReadContentAsync().ConfigureAwait(true);
    }

    // What the chosen folder holds: as its own link knows it, or as the main one does before there is a link.
    private async Task ReadContentAsync()
    {
        var tree = IsOfFiles ? null : CreateContent();
        _content = tree;
        try
        {
            var read = tree is null ? [] : await tree.ReadAsync(string.Empty).ConfigureAwait(true);

            // Another folder was typed meanwhile, and its content is on its way.
            if (ReferenceEquals(tree, _content))
            {
                Fill(Content, read);
                OnPropertyChanged(nameof(HasContent));
            }
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Tell(exception);
        }
    }

    private RemoteTree? CreateContent()
    {
        var remote = RemoteFolder.Trim().Trim('/');
        if (_link is { Profile: var profile } && string.Equals(remote, profile.RemoteFolder, StringComparison.Ordinal))
        {
            var taken = _host.Links.Where(link => string.Equals(link.Profile.Main, _link.Name, StringComparison.Ordinal)).SelectMany(link => RemotePaths.Of(link.Profile));
            return new RemoteTree(_host, _link.Name, string.Empty, profile.ExcludedFolders, Tell) { Taken = [.. taken] };
        }

        return remote.Length > 0 && _host.Links is [var main, ..] ? new RemoteTree(_host, main.Name, remote, _link?.Profile.ExcludedFolders ?? [], Tell) : null;
    }

    partial void OnChosenRemoteChanged(RemoteNode? value)
    {
        if (value is null)
        {
            return;
        }

        if (_mayTakeFile)
        {
            _files = value.IsFolder ? [] : [value.Name];
            OnPropertyChanged(nameof(Files));
            OnPropertyChanged(nameof(IsOfFiles));
        }

        var remote = value.IsFolder ? value.Path : RemoteTree.ParentOf(value.Path);
        if (string.Equals(remote, RemoteFolder, StringComparison.Ordinal))
        {
            OnRemoteFolderChanged(remote);
        }

        RemoteFolder = remote;
        SaveCommand.NotifyCanExecuteChanged();
    }

    // It tells its own failure, and nobody waits for it.
    partial void OnRemoteFolderChanged(string value) => _ = ReadContentAsync();

    [RelayCommand]
    private async Task BrowseAsync() => Folder = await _desk.PickFolderAsync(UserText.Of("signIn.chooseFolder")).ConfigureAwait(true) ?? Folder;

    [RelayCommand]
    private void Cancel() => _close();

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        Notice = string.Empty;
        try
        {
            if (await ApplyAsync(cancellationToken).ConfigureAwait(true) is { } problem)
            {
                Notice = ProblemText.Of(problem);
                return;
            }

            _close();
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Tell(exception);
        }
    }

    private async Task<LinkProblem?> ApplyAsync(CancellationToken cancellationToken)
    {
        var pair = new FolderPair(Folder.Trim(), RemoteFolder.Trim().Trim('/'), _files) { Excluded = _content?.ReadLeftOut() };
        if (_link is null)
        {
            return await _host.AddAsync(pair, cancellationToken).ConfigureAwait(true);
        }

        // Read before the change, after which the link has another profile.
        var before = _link.Profile;
        var isElsewhere = !string.Equals(pair.Folder, before.Folder, StringComparison.Ordinal) || !string.Equals(pair.RemoteFolder, before.RemoteFolder, StringComparison.Ordinal);
        if (isElsewhere)
        {
            return await _host.ChangeAsync(_link.Name, pair, cancellationToken).ConfigureAwait(true);
        }

        return pair.Excluded is { } leftOut && !leftOut.ToHashSet(StringComparer.Ordinal).SetEquals(before.ExcludedFolders)
            ? await _host.ExcludeAsync(_link.Name, leftOut).ConfigureAwait(true)
            : null;
    }

    private static void Fill(ObservableCollection<RemoteNode> nodes, IReadOnlyList<RemoteNode> read)
    {
        nodes.Clear();
        foreach (var node in read)
        {
            nodes.Add(node);
        }
    }

    private void Tell(Exception exception) => Notice = ProblemText.Of(exception);
}
