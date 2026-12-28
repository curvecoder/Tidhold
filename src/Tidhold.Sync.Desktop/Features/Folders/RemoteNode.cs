using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>A file or a folder of Tidhold in a tree. What a folder holds is read when it is opened.</summary>
public sealed partial class RemoteNode : ObservableObject
{
    private readonly RemoteTree _tree;
    private bool _isRead;

    internal RemoteNode(RemoteTree tree, KnownEntry entry)
    {
        (_tree, Path, Name, IsFolder) = (tree, entry.Path, entry.Name, entry.IsFolder);
        Icon = entry.IsFolder ? IconKind.Folder : IconCatalog.OfFile(entry.Name);
        if (IsFolder)
        {
            // The tree draws an arrow only before something that has children.
            Children.Add(new RemoteNode(tree, new KnownEntry(string.Empty, IsFolder: false)));
        }
    }

    public string Path { get; }

    public string Name { get; }

    public bool IsFolder { get; }

    public IconKind Icon { get; }

    public ObservableCollection<RemoteNode> Children { get; } = [];

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>Whether the user may choose: not below a folder that is left out itself, nor what another link or a filter takes.</summary>
    public bool CanChoose => !_tree.IsDecided(Path, IsFolder);

    public bool IsSynchronised
    {
        get => CanChoose && !_tree.IsLeftOut(Path);
        set
        {
            _tree.Choose(Path, value);
            Refresh();
        }
    }

    internal async Task ReadAsync()
    {
        if (_isRead || !IsFolder)
        {
            return;
        }

        _isRead = true;
        var entries = await _tree.ReadAsync(Path).ConfigureAwait(true);
        Children.Clear();
        foreach (var entry in entries)
        {
            Children.Add(entry);
        }
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
        {
            // It tells its own failure, and nobody waits for it.
            _ = _tree.OpenAsync(this);
        }
    }

    /// <summary>Shows the choices again, here and below, after one changed elsewhere.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(CanChoose));
        OnPropertyChanged(nameof(IsSynchronised));
        foreach (var child in Children)
        {
            child.Refresh();
        }
    }
}
