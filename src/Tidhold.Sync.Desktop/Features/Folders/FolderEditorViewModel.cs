using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>Adds a linked folder or file, or changes one.</summary>
public sealed partial class FolderEditorViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;
    private readonly Action _close;
    private readonly ISyncLink? _link;
    private readonly bool _mayTakeFile;

    // What the server told while the page is open: each letter typed must not ask it again.
    private Dictionary<string, Task<IReadOnlyList<KnownEntry>>> _space = new(StringComparer.Ordinal);

    // The choices when the page opened. Only what the user changes is saved: a round may leave out more meanwhile.
    private readonly IReadOnlyList<string> _before;

    // Shared by the trees: a list stays on screen while the next one is read, and what is cleared there counts.
    private HashSet<string> _leftOut;
    private IReadOnlyList<string> _files;
    private RemoteTree? _content;

    // What Tidhold still holds of what was just left out.
    private LeftOutEntries _found = LeftOutEntries.None;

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
        _before = link?.Profile.ExcludedFolders ?? [];
        _leftOut = _before.ToHashSet(StringComparer.OrdinalIgnoreCase);
        _mayTakeFile = link is null && files.Count == 0;
        IsChoosingRemote = link is null;
        Filters = new FilterListViewModel(link?.Profile.Filters ?? [], LocalNames.Of(host.Settings), RefreshContent, link is null ? ProposeFilters(host) : []);
        HasSameChoices = link is { Profile.HasSameChoices: true };
        ChosenSource = RemoteSource.Own;
        Folder = folder;
        RemoteFolder = link?.Profile.RemoteFolder ?? (files.Count > 0 ? string.Empty : Path.GetFileName(folder));
        Title = (link, files) switch
        {
            (null, []) => UserText.Of("folders.addFolder"),
            (null, _) => UserText.Of("folders.addFile"),
            _ => files.Count > 0 ? string.Join(", ", files) : AllLinks.LabelOf(link.Profile),
        };
    }

    /// <summary>Told, once the link is saved, what Tidhold still holds of what the user left out.</summary>
    internal Action<string, LeftOutEntries>? OnSaved { get; init; }

    public string Title { get; }

    /// <summary>The files synchronised alone, or empty.</summary>
    public string Files => string.Join(", ", _files);

    public bool IsOfFiles => _files.Count > 0;

    /// <summary>Whether this is the main folder, which may follow everything.</summary>
    public bool IsMain => _link is { Profile.Main.Length: 0 };

    /// <summary>Whether it may go with all the files of Tidhold: the main folder does, or a new one when there is none.</summary>
    private bool MayFollowAll => Share is null && (IsMain || (_link is null && !IsOfFiles && _host.Links.All(link => link.Profile.Main.Length > 0)));

    public bool IsNew => _link is null;

    /// <summary>The user's own files, then what others share. A link keeps the one it was made with.</summary>
    public ObservableCollection<RemoteSource> Sources { get; } = [];

    /// <summary>Whether there is something to choose between.</summary>
    public bool HasSources => Sources.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoteDetail), nameof(IsReadOnly), nameof(IsFolderShown))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial RemoteSource? ChosenSource { get; set; }

    /// <summary>Whether what is chosen can only be received.</summary>
    public bool IsReadOnly => ChosenSource?.Share is { IsReadOnly: true };

    /// <summary>Whether a folder is to be chosen: a file shared on its own has none.</summary>
    public bool IsFolderShown => ChosenSource?.Share is not { IsFile: true };

    /// <summary>Name of the share a link was made with, or empty.</summary>
    public string ShareLabel => _link?.Profile.ShareLabel ?? string.Empty;

    public bool IsOfShare => ShareLabel.Length > 0;

    private Guid? Share => _link is null ? ChosenSource?.Share?.Id : _link.Profile.Share;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Folder { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string RemoteFolder { get; set; }

    /// <summary>What may be chosen in Tidhold.</summary>
    public string RemoteDetail => (MayFollowAll, _mayTakeFile) switch
    {
        _ when Share is not null => UserText.Of("folders.shareDetail"),
        (true, _) => UserText.Of("folders.remoteOrAll"),
        (_, true) => UserText.Of("folders.remoteOrFile"),
        _ => UserText.Of("folders.remoteDetail"),
    };

    /// <summary>What was clicked in the tree of Tidhold: a folder, or a file to synchronise alone.</summary>
    [ObservableProperty]
    public partial RemoteNode? ChosenRemote { get; set; }

    /// <summary>Whether the files of Tidhold replace those that differ in a new folder, instead of keeping both.</summary>
    [ObservableProperty]
    public partial bool IsTidholdRight { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    /// <summary>Folders of Tidhold to choose from.</summary>
    public ObservableCollection<RemoteNode> RemoteFolders { get; } = [];

    public bool HasRemoteFolders => RemoteFolders.Count > 0;

    /// <summary>Whether they are shown. A link that has its folder already leaves the room to its content.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRemoteTreeShown))]
    public partial bool IsChoosingRemote { get; set; }

    public bool IsRemoteTreeShown => IsChoosingRemote && HasRemoteFolders;

    /// <summary>Patterns of what is left out.</summary>
    public FilterListViewModel Filters { get; }

    /// <summary>What the link holds, to leave some of it out.</summary>
    public ObservableCollection<RemoteNode> Content { get; } = [];

    public bool HasContent => Content.Count > 0;

    private bool CanSave => !string.IsNullOrWhiteSpace(Folder) && (!string.IsNullOrWhiteSpace(RemoteFolder) || IsOfFiles || MayFollowAll || Share is not null);

    /// <summary>Reads the first level of both trees.</summary>
    internal async Task ReadAsync()
    {
        try
        {
            // First, the choice between the user's files and those of others. A server that does not know it offers none.
            if (_link is null && Sources.Count == 0)
            {
                Sources.Add(ChosenSource ?? RemoteSource.Own);
                foreach (var share in (await _host.ReadSharesAsync(CancellationToken.None).ConfigureAwait(true)).Where(share => _mayTakeFile || !share.IsFile))
                {
                    Sources.Add(RemoteSource.Of(share));
                }

                OnPropertyChanged(nameof(HasSources));
            }
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Tell(exception);
        }

        await ReadFoldersAsync().ConfigureAwait(true);
    }

    private async Task ReadFoldersAsync()
    {
        try
        {
            var tree = new RemoteTree(ReadSpaceAsync, new HashSet<string>(StringComparer.OrdinalIgnoreCase), Tell) { OnlyFolders = !_mayTakeFile };
            var source = ChosenSource;
            var read = await tree.ReadAsync(string.Empty).ConfigureAwait(true);
            if (!ReferenceEquals(source, ChosenSource))
            {
                // Another one was chosen meanwhile, and its folders are on their way.
                return;
            }

            Fill(RemoteFolders, read);
            TellRemoteFolders();
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Tell(exception);
        }

        await ReadContentAsync().ConfigureAwait(true);
    }

    // What both folders hold, so that a part may be left out before anything is sent or downloaded.
    private async Task ReadContentAsync()
    {
        var tree = IsOfFiles ? null : CreateContent();
        _content = tree;
        var read = tree is null ? [] : await tree.ReadAsync(string.Empty).ConfigureAwait(true);

        // Another folder was typed meanwhile, and its content is on its way.
        if (ReferenceEquals(tree, _content))
        {
            Fill(Content, read);
            OnPropertyChanged(nameof(HasContent));
            await ReadOthersAsync(tree, RemoteFolder.Trim().Trim('/')).ConfigureAwait(true);
        }
    }

    private RemoteTree CreateContent()
    {
        var (folder, remote) = (Folder.Trim(), RemoteFolder.Trim().Trim('/'));
        var profile = _link?.Profile ?? _host.Profile;
        var wanted = profile is null ? null : profile with { Folder = folder, RemoteFolder = remote, Files = [], Share = Share };
        var taken = wanted is null || !Path.IsPathFullyQualified(folder) ? [] : FindTaken(wanted);
        return new RemoteTree(path => ReadBothAsync(folder, remote, path), _leftOut, Tell) { Taken = taken, Filters = Filters.Read, OnChoice = ShowOthers };
    }

    private void TellRemoteFolders()
    {
        OnPropertyChanged(nameof(HasRemoteFolders));
        OnPropertyChanged(nameof(IsRemoteTreeShown));
    }

    private void RefreshContent()
    {
        foreach (var node in Content)
        {
            node.Refresh();
        }

        ShowOthers();
    }

    // What the other links have, and what they had: the change leaves it out, or its old copies would be sent.
    private IReadOnlyList<string> FindTaken(SyncProfile wanted)
    {
        // A new folder that follows everything takes the place of the main one, to which the others were added.
        var name = _link?.Name ?? (wanted.RemoteFolder.Length == 0 && MayFollowAll ? SyncProfile.DefaultName : string.Empty);
        var links = _host.Links.Select(link => (link.Name, link.Profile)).ToList();
        var released = _link is null ? [] : TakenPaths.Released(name, _link.Profile, wanted, links);
        return [.. TakenPaths.Of(name, wanted, links), .. released];
    }

    private async Task<IReadOnlyList<KnownEntry>> ReadBothAsync(string folder, string remote, string path)
    {
        var onComputer = await _desk.ReadFolderAsync(folder, path, _host.Settings).ConfigureAwait(true);
        IReadOnlyList<KnownEntry> inTidhold = [];
        try
        {
            inTidhold = await ReadRemoteAsync(remote, path).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // The user may still choose among the files of the computer.
            Tell(exception);
        }

        return [.. inTidhold.UnionBy(onComputer, entry => entry.Path, StringComparer.OrdinalIgnoreCase).OrderBy(entry => !entry.IsFolder).ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    // As its own link knows it, or as the server tells it for another folder.
    private async Task<IReadOnlyList<KnownEntry>> ReadRemoteAsync(string remote, string path)
    {
        if (_link is { Profile: var profile } && string.Equals(remote, profile.RemoteFolder, StringComparison.Ordinal))
        {
            return await _host.ListAsync(_link.Name, path).ConfigureAwait(true);
        }

        if (remote.Length == 0)
        {
            return MayFollowAll || Share is not null ? await ReadSpaceAsync(path).ConfigureAwait(true) : [];
        }

        var entries = await ReadSpaceAsync(path.Length == 0 ? remote : $"{remote}/{path}").ConfigureAwait(true);
        return [.. entries.Select(entry => entry with { Path = entry.Path[(remote.Length + 1)..] })];
    }

    private Task<IReadOnlyList<KnownEntry>> ReadSpaceAsync(string folder)
    {
        if (_space.TryGetValue(folder, out var known) && !known.IsFaulted)
        {
            return known;
        }

        return _space[folder] = AskAsync();

        // A folder its parent does not have is not asked for: it is a name being typed.
        async Task<IReadOnlyList<KnownEntry>> AskAsync()
        {
            var isKnown = folder.Length == 0 || (await ReadSpaceAsync(RemoteTree.ParentOf(folder)).ConfigureAwait(true)).Any(entry => entry.IsFolder && string.Equals(entry.Path, folder, StringComparison.OrdinalIgnoreCase));
            return isKnown ? await _host.BrowseAsync(folder, Share, CancellationToken.None).ConfigureAwait(true) : [];
        }
    }

    // The folders and the names typed for the last one mean nothing in this one.
    partial void OnChosenSourceChanged(RemoteSource? value)
    {
        if (_link is not null || Sources.Count == 0)
        {
            return;
        }

        ForgetTaken();
        _space = new Dictionary<string, Task<IReadOnlyList<KnownEntry>>>(StringComparer.Ordinal);
        _leftOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ChosenRemote = null;
        if (_mayTakeFile)
        {
            _files = value?.Share is { IsFile: true } file ? [file.Name] : [];
            OnPropertyChanged(nameof(Files));
            OnPropertyChanged(nameof(IsOfFiles));
        }

        Fill(RemoteFolders, []);
        TellRemoteFolders();
        RemoteFolder = string.Empty;
        _ = ReadContentAsync();
        if (IsFolderShown)
        {
            _ = ReadFoldersAsync();
        }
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

    // They tell their own failure, and nobody waits for them.
    partial void OnRemoteFolderChanged(string value)
    {
        ForgetTaken();
        _ = ReadContentAsync();
    }

    partial void OnFolderChanged(string value)
    {
        // The names cleared in another folder mean nothing in this one, unless the link moves with its files. Those taken from
        // another computer are about the folder of Tidhold, and stay.
        if (_link is null)
        {
            _leftOut = new HashSet<string>(_taken.SelectMany(choices => choices.Excluded), StringComparer.OrdinalIgnoreCase);
            Fill(Content, []);
            OnPropertyChanged(nameof(HasContent));
        }

        _ = ReadContentAsync();
    }

    [RelayCommand]
    private async Task BrowseAsync() => Folder = await _desk.PickFolderAsync(UserText.Of("signIn.chooseFolder")).ConfigureAwait(true) ?? Folder;

    [RelayCommand]
    private void ChooseRemote() => IsChoosingRemote = !IsChoosingRemote;

    [RelayCommand]
    private void Cancel() => _close();

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        Notice = string.Empty;
        if (!IsOfFiles && !Filters.IsReady())
        {
            return;
        }

        try
        {
            if (await ApplyAsync(cancellationToken).ConfigureAwait(true) is { } problem)
            {
                Notice = ProblemText.Of(problem);
                return;
            }

            _close();
            if (_link is not null)
            {
                OnSaved?.Invoke(_link.Name, _found);
            }
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Tell(exception);
        }
    }

    private async Task<LinkProblem?> ApplyAsync(CancellationToken cancellationToken)
    {
        var pair = new FolderPair(Folder.Trim(), RemoteFolder.Trim().Trim('/'), _files)
        {
            Excluded = IsOfFiles ? [] : [.. _leftOut.Except(_before, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)],
            Filters = IsOfFiles ? FilterChange.None : Filters.ReadChange() ?? FilterChange.None,
            HasSameChoices = IsOfFiles || HasSameChoices == (_link is { Profile.HasSameChoices: true }) ? null : HasSameChoices,
            ChoicesSeenAt = ChoicesSeenAt,
            Share = _link is null ? ChosenSource?.Share : null,
            First = IsNew && IsTidholdRight ? FirstComparison.ServerIsRight : FirstComparison.KeepsBoth,
            TakenBack = IsOfFiles ? [] : [.. _before.Except(_leftOut, StringComparer.OrdinalIgnoreCase)],
        };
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

        // Kept with the exclusions: between the two, the others could be told of what is only for this computer.
        var decision = pair.HasSameChoices is not null || pair.ChoicesSeenAt > before.ChoicesSeenAt ? new ChoicesDecision(pair.ChoicesSeenAt, pair.HasSameChoices) : null;
        if (!pair.Filters.IsNone || pair.Excluded.Count + pair.TakenBack.Count > 0)
        {
            (var problem, _found) = await _host.ExcludeAsync(_link.Name, pair.Excluded, pair.TakenBack, pair.Filters, decision).ConfigureAwait(true);
            return problem;
        }

        if (decision is not null)
        {
            await _host.KeepChoicesAsync(_link.Name, pair.ChoicesSeenAt, pair.HasSameChoices).ConfigureAwait(true);
        }

        return null;
    }

    // A folder taken out of the main one would otherwise send all that the main one leaves out.
    private static IReadOnlyList<ExclusionFilter> ProposeFilters(ISyncHost host) => host.Links.FirstOrDefault(link => link.Profile.Main.Length == 0)?.Profile.ReadFiltersForAll() ?? [];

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
