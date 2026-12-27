using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>The files of Tidhold as a link knows them, and what the user leaves out of them.</summary>
internal sealed class RemoteTree
{
    private readonly ISyncHost _host;
    private readonly string _link;
    private readonly string _top;
    private readonly Action<Exception> _onFailure;
    private readonly HashSet<string> _leftOut;

    /// <summary>Reads nothing yet.</summary>
    /// <param name="host">The synchronisation.</param>
    /// <param name="link">Link whose files are shown.</param>
    /// <param name="top">Folder the tree begins at, or empty. The paths are told from it.</param>
    /// <param name="leftOut">Files and folders left out so far.</param>
    /// <param name="onFailure">Tells the user that the files could not be read.</param>
    public RemoteTree(ISyncHost host, string link, string top, IEnumerable<string> leftOut, Action<Exception> onFailure)
    {
        (_host, _link, _top, _onFailure) = (host, link, top, onFailure);
        _leftOut = leftOut.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether the files are hidden, to choose a folder.</summary>
    public bool OnlyFolders { get; init; }

    /// <summary>What other links take, which this one can only leave out.</summary>
    public IReadOnlyList<string> Taken { get; init; } = [];

    public IReadOnlyList<string> ReadLeftOut() => [.. _leftOut.Order(StringComparer.Ordinal)];

    public bool IsLeftOut(string path) => _leftOut.Contains(path);

    /// <summary>Whether the choice was made above: by a folder left out, or by another link.</summary>
    public bool IsDecided(string path) => _leftOut.Any(folder => IsBelow(path, folder)) || Taken.Any(taken => IsBelow(path, taken) || string.Equals(path, taken, StringComparison.OrdinalIgnoreCase));

    public void Choose(string path, bool isSynchronised)
    {
        if (isSynchronised)
        {
            _leftOut.Remove(path);
            return;
        }

        // What is below follows it from now on.
        _leftOut.RemoveWhere(other => IsBelow(other, path));
        _leftOut.Add(path);
    }

    public async Task<IReadOnlyList<RemoteNode>> ReadAsync(string folder)
    {
        var start = _top.Length > 0 ? _top + "/" : string.Empty;
        var known = (await _host.ListAsync(_link, (start + folder).TrimEnd('/')).ConfigureAwait(true)).Select(entry => entry with { Path = entry.Path[start.Length..] }).ToList();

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
