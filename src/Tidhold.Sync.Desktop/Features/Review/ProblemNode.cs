using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>A file left alone, or a folder that holds some, in the tree of the page. The user ticks what to act on.</summary>
public sealed partial class ProblemNode : ObservableObject
{
    private readonly Action _onTicked;
    private bool? _isTicked = false;

    /// <summary>Makes a node.</summary>
    /// <param name="link">Name of the link.</param>
    /// <param name="path">Path from the top of the linked folder. Empty for that folder itself.</param>
    /// <param name="name">What is shown.</param>
    /// <param name="problem">Why it is left alone, or null for a folder that only holds such files.</param>
    /// <param name="children">What it holds.</param>
    /// <param name="onTicked">Called when the user ticks something.</param>
    internal ProblemNode(string link, string path, string name, SyncProblem? problem, IReadOnlyList<ProblemNode> children, Action onTicked)
    {
        (Link, Path, Name, Problem, Children, _onTicked) = (link, path, name, problem, [.. children], onTicked);
        foreach (var child in children)
        {
            child.Parent = this;
        }

        Icon = problem is null || children.Count > 0 ? IconKind.Folder : IconCatalog.OfFile(name);
        Files = children.Sum(child => child.Files) + (problem is null ? 0 : 1);
        Reason = problem is null ? CountOf(Files) : UserText.Of(ReasonOf(problem.Kind));

        // The words of the server or of the system, when they tell more than the reason.
        Detail = problem is { Kind: SyncProblemKind.Refused or SyncProblemKind.NoAccess or SyncProblemKind.DiskRefuses } ? problem.Reason : null;
    }

    internal string Link { get; }

    public string Path { get; }

    public string Name { get; }

    public IconKind Icon { get; }

    /// <summary>Why the file is left alone, or how many are in the folder.</summary>
    public string Reason { get; }

    public string? Detail { get; }

    /// <summary>Files left alone, here and below.</summary>
    public int Files { get; }

    public ObservableCollection<ProblemNode> Children { get; }

    internal SyncProblem? Problem { get; }

    internal ProblemNode? Parent { get; private set; }

    /// <summary>Whether it is a folder that holds files left alone.</summary>
    public bool IsFolder => Children.Count > 0;

    /// <summary>The linked folder itself is not ticked: it is removed in the page of the folders.</summary>
    public bool CanTick => Path.Length > 0;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>
    /// Whether the user chose it, with all it holds. Null when only a part of it is chosen: a folder is never chosen by the
    /// files the user ticked in it, since it also holds files that go well.
    /// </summary>
    public bool? IsTicked
    {
        get => _isTicked;
        set
        {
            if (_isTicked == value)
            {
                return;
            }

            _isTicked = value ?? false;
            OnPropertyChanged();
            foreach (var child in Children)
            {
                child.Tick(value ?? false);
            }

            for (var above = Parent; above is not null; above = above.Parent)
            {
                above.Set(above.Children.Any(child => child.IsTicked != false) ? null : false);
            }

            _onTicked();
        }
    }

    /// <summary>The highest nodes that are chosen, here and below.</summary>
    internal IEnumerable<ProblemNode> ReadTicked() => IsTicked switch
    {
        true => [this],
        null => Children.SelectMany(child => child.ReadTicked()),
        false => [],
    };

    /// <summary>The files left alone, here and below.</summary>
    internal IEnumerable<SyncProblem> ReadProblems() => (Problem is null ? [] : new[] { Problem }).Concat(Children.SelectMany(child => child.ReadProblems()));

    internal IEnumerable<ProblemNode> ReadAll() => Children.SelectMany(child => child.ReadAll()).Prepend(this);

    internal static string CountOf(int files) => files == 1 ? UserText.Of("review.fileOne") : UserText.Of("review.fileMany", files);

    private static string ReasonOf(SyncProblemKind kind) => $"reason.{char.ToLowerInvariant(kind.ToString()[0])}{kind.ToString()[1..]}";

    private void Tick(bool isTicked)
    {
        Set(isTicked);
        foreach (var child in Children)
        {
            child.Tick(isTicked);
        }
    }

    private void Set(bool? isTicked)
    {
        if (_isTicked != isTicked)
        {
            _isTicked = isTicked;
            OnPropertyChanged(nameof(IsTicked));
        }
    }
}
