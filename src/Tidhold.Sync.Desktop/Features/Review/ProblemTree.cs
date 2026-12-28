using System.Collections.ObjectModel;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>The files left alone, by folder. Hundreds of them often lie in a few folders, which the user can then act on at once.</summary>
/// <param name="onTicked">Called when the user ticks something.</param>
internal sealed class ProblemTree(Action onTicked)
{
    private IReadOnlyList<(string Link, SyncProblem Problem)> _shown = [];
    private bool _isShowing;

    public ObservableCollection<ProblemNode> Nodes { get; } = [];

    /// <summary>Files shown.</summary>
    public int Count => _shown.Count;

    /// <summary>Shows the files left alone of some links. What the user opened and ticked stays so.</summary>
    public void Show(IReadOnlyList<(ISyncLink Link, IReadOnlyList<SyncProblem> Problems)> links)
    {
        List<(string Link, SyncProblem Problem)> next = [.. links.SelectMany(each => each.Problems.Select(problem => (each.Link.Name, problem)))];
        if (next.SequenceEqual(_shown))
        {
            return;
        }

        var before = Nodes.SelectMany(node => node.ReadAll()).ToList();
        var open = before.Where(node => node.IsExpanded).Select(KeyOf).ToHashSet();
        var ticked = Nodes.SelectMany(node => node.ReadTicked()).Select(KeyOf).ToHashSet();
        var known = before.Select(KeyOf).ToHashSet();
        (_shown, _isShowing) = (next, true);
        Nodes.Clear();
        var tops = links.Where(each => each.Problems.Count > 0).Select(each => (each.Link, Nodes: MakeLevel(each.Link.Name, string.Empty, each.Problems))).ToList();
        foreach (var (link, nodes) in tops)
        {
            // The name of the linked folder is only needed to tell it from another.
            var shown = links.Count > 1 ? [new ProblemNode(link.Name, string.Empty, link.Profile.Folder, null, nodes, OnTicked)] : nodes;
            foreach (var node in shown)
            {
                Nodes.Add(node);
            }
        }

        foreach (var node in Nodes.SelectMany(node => node.ReadAll()).ToList())
        {
            // Only a linked folder opens by itself: the others may hold thousands of files, long to draw.
            node.IsExpanded = open.Contains(KeyOf(node)) || (!node.CanTick && !known.Contains(KeyOf(node)));
            if (ticked.Contains(KeyOf(node)))
            {
                node.IsTicked = true;
            }
        }

        _isShowing = false;
    }

    private void OnTicked()
    {
        if (!_isShowing)
        {
            onTicked();
        }
    }

    private static (string Link, string Path, bool IsFolder) KeyOf(ProblemNode node) => (node.Link, node.Path, node.IsFolder);

    // What one folder holds. A folder that only holds another one is shown with it, on one line.
    private List<ProblemNode> MakeLevel(string link, string above, IReadOnlyList<SyncProblem> problems)
    {
        var start = above.Length == 0 ? 0 : above.Length + 1;
        var nodes = new List<ProblemNode>();
        foreach (var held in problems.GroupBy(problem => NextName(problem.Path, start), StringComparer.Ordinal))
        {
            var path = above.Length == 0 ? held.Key : $"{above}/{held.Key}";
            var own = held.FirstOrDefault(problem => problem.Path.Length == path.Length);
            List<SyncProblem> below = [.. held.Where(problem => problem.Path.Length > path.Length)];
            var children = MakeLevel(link, path, below);
            nodes.Add(own is null && children is [{ IsFolder: true, Problem: null } only]
                ? new ProblemNode(link, only.Path, $"{held.Key}/{only.Name}", null, [.. only.Children], OnTicked)
                : new ProblemNode(link, path, held.Key, own, children, OnTicked));
        }

        return [.. nodes.OrderBy(node => !node.IsFolder).ThenBy(node => node.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static string NextName(string path, int start) => path.IndexOf('/', start) is var end and > 0 ? path[start..end] : path[start..];
}
