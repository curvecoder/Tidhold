using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>Finds the filters that leave out what the user ticked, and nothing else.</summary>
internal sealed class ExclusionPlanner(ISyncHost host)
{
    // Read once: hundreds of files are often ticked in the same folder.
    private readonly Dictionary<(string Link, string Folder), IReadOnlyList<KnownEntry>> _known = [];

    /// <summary>The line to confirm, or the path of another entry that its filters would leave out as well.</summary>
    public async Task<(ExclusionLine? Line, string? Other)> PlanAsync(ISyncLink link, ProblemNode node)
    {
        var filters = await FiltersOfAsync(link, node).ConfigureAwait(true);
        for (var end = node.Path.IndexOf('/', StringComparison.Ordinal); end > 0; end = node.Path.IndexOf('/', end + 1))
        {
            // A filter leaves the case aside: "Docs/a.txt" is also the file of a folder "docs".
            var above = node.Path[..end];
            if (await FindOtherAsync(link, above, [ExclusionFilter.At(above, isFolder: true)]).ConfigureAwait(true) is { } twin)
            {
                return (null, twin);
            }
        }

        return await FindOtherAsync(link, node.Path, filters).ConfigureAwait(true) is { } other
            ? (null, other)
            : (new ExclusionLine(link, filters, node.Icon), null);
    }

    // What is left alone may be a folder even when nothing is shown below it: a link that took its place, or one that cannot
    // be read. A filter of files would then let it go once it is back, and what Tidhold holds could be deleted.
    private async Task<IReadOnlyList<ExclusionFilter>> FiltersOfAsync(ISyncLink link, ProblemNode node)
    {
        var isFolder = node.IsFolder
            ? true
            : (await ReadAsync(link, ParentOf(node.Path)).ConfigureAwait(true)).FirstOrDefault(entry => string.Equals(entry.Path, node.Path, StringComparison.Ordinal))?.IsFolder;
        return isFolder is { } known
            ? [ExclusionFilter.At(node.Path, known)]
            : [ExclusionFilter.At(node.Path, isFolder: false), ExclusionFilter.At(node.Path, isFolder: true)];
    }

    private async Task<string?> FindOtherAsync(ISyncLink link, string path, IReadOnlyList<ExclusionFilter> filters) =>
        (await ReadAsync(link, ParentOf(path)).ConfigureAwait(true)).FirstOrDefault(entry =>
            !string.Equals(entry.Path, path, StringComparison.Ordinal) && ExclusionFilter.Any(filters, entry.Path, entry.IsFolder ? EntryKind.Folder : EntryKind.File))?.Path;

    private async Task<IReadOnlyList<KnownEntry>> ReadAsync(ISyncLink link, string folder)
    {
        if (!_known.TryGetValue((link.Name, folder), out var entries))
        {
            entries = await host.ListAsync(link.Name, folder).ConfigureAwait(true);
            _known[(link.Name, folder)] = entries;
        }

        return entries;
    }

    private static string ParentOf(string path) => path[..Math.Max(path.LastIndexOf('/'), 0)];
}
