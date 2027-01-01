using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>Files and folders, and what the user leaves out of them.</summary>
internal sealed class RemoteTree
{
    private readonly Func<string, Task<IReadOnlyList<KnownEntry>>> _read;
    private readonly Action<Exception> _onFailure;
    private readonly HashSet<string> _leftOut;

    /// <summary>Reads nothing yet.</summary>
    /// <param name="read">Tells what a folder holds. It is empty for the top.</param>
    /// <param name="leftOut">Files and folders left out so far, which the choices of the user change. It ignores the case.</param>
    /// <param name="onFailure">Tells the user that the files could not be read.</param>
    public RemoteTree(Func<string, Task<IReadOnlyList<KnownEntry>>> read, HashSet<string> leftOut, Action<Exception> onFailure)
    {
        (_read, _leftOut, _onFailure) = (read, leftOut, onFailure);
    }

    /// <summary>Whether the files are hidden, to choose a folder.</summary>
    public bool OnlyFolders { get; init; }

    /// <summary>What other links take, which this one can only leave out.</summary>
    public IReadOnlyList<string> Taken { get; init; } = [];

    /// <summary>Patterns of what is left out, which the user may change while the tree is shown.</summary>
    public Func<IReadOnlyList<ExclusionFilter>> Filters { get; init; } = () => [];

    /// <summary>Told after the user ticked or cleared something.</summary>
    public Action OnChoice { get; init; } = () => { };

    public bool IsLeftOut(string path) => _leftOut.Contains(path);

    /// <summary>Whether the choice was made elsewhere: by a folder left out above, by another link or by a filter.</summary>
    public bool IsDecided(string path, bool isFolder) => ExclusionFilter.Any(Filters(), path, isFolder ? EntryKind.Folder : EntryKind.File) || _leftOut.Any(folder => IsBelow(path, folder)) || Taken.Any(taken => IsBelow(path, taken) || string.Equals(path, taken, StringComparison.OrdinalIgnoreCase));

    public void Choose(string path, bool isSynchronised)
    {
        if (isSynchronised)
        {
            _leftOut.Remove(path);
            OnChoice();
            return;
        }

        // What is below follows it from now on.
        _leftOut.RemoveWhere(other => IsBelow(other, path));
        _leftOut.Add(path);
        OnChoice();
    }

    public async Task<IReadOnlyList<RemoteNode>> ReadAsync(string folder)
    {
        var known = await _read(folder).ConfigureAwait(true);

        // Left out, then deleted in Tidhold: without a line, the user could not take the name back.
        var gone = _leftOut.Where(path => string.Equals(ParentOf(path), folder, StringComparison.OrdinalIgnoreCase))
            .Except(known.Select(entry => entry.Path), StringComparer.OrdinalIgnoreCase)
            .Select(path => new KnownEntry(path, IsFolder: true));
        return [.. known.Concat(gone).Where(entry => entry.IsFolder || !OnlyFolders).Select(entry => new RemoteNode(this, entry))];
    }

    /// <summary>Reads what a folder holds after the user opened it.</summary>
    public async Task OpenAsync(RemoteNode node)
    {
        try
        {
            await node.ReadAsync().ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            _onFailure(exception);
        }
    }

    private static bool IsBelow(string path, string folder) => path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    public static string ParentOf(string path) => path.LastIndexOf('/') is >= 0 and var end ? path[..end] : string.Empty;
}
