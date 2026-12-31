using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>What the user does with the files left alone (ADR 0070): keep them out for good, or hear no more of them.</summary>
public sealed partial class ReviewViewModel
{
    // Several links may each have files in Tidhold to ask about.
    private readonly Queue<(string Link, LeftOutEntries Found)> _questions = new();
    private int _ignored;

    /// <summary>What is about to be left out, one line each, or none before the user asks.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming), nameof(ExclusionQuestion))]
    public partial IReadOnlyList<ExclusionLine> Exclusions { get; private set; } = [];

    /// <summary>Whether what the user confirmed is being applied.</summary>
    [ObservableProperty]
    public partial bool IsExcluding { get; private set; }

    public bool IsConfirming => Exclusions.Count > 0;

    public string ExclusionQuestion => Exclusions.Count == 1 ? UserText.Of("review.excludeOne") : UserText.Of("review.excludeMany", Exclusions.Count);

    /// <summary>What becomes of the files Tidhold still holds once they are left out, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLeftover), nameof(IsEmpty))]
    public partial LeftoverViewModel? Leftover { get; private set; }

    public bool HasLeftover => Leftover is not null;

    /// <summary>What was done at the user's request.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDone))]
    public partial string Done { get; private set; } = string.Empty;

    public bool HasDone => Done.Length > 0;

    public bool HasIgnored => _ignored > 0;

    public string Ignored => _ignored == 1 ? UserText.Of("review.ignoredOne") : UserText.Of("review.ignoredMany", _ignored);

    private bool HasTicked => ReadTicked().Any();

    // A link of a few files follows them by their name, and has no filters.
    private bool CanExclude => HasTicked && !IsExcluding && ReadTicked().All(node => _host.Links.Any(link => IsOf(link, node.Link) && link.Profile.Files.Count == 0));

    private void ShowProblems(IReadOnlyList<(ISyncLink Link, SyncStatus Status)> waiting)
    {
        var (shown, ignored) = (new List<(ISyncLink, IReadOnlyList<SyncProblem>)>(), 0);
        foreach (var (link, status) in waiting)
        {
            var known = link.Profile.Ignored.ToHashSet();
            List<SyncProblem> told = known.Count == 0 ? [.. status.Problems] : [.. status.Problems.Where(problem => !known.Contains(IgnoredProblem.Of(problem)))];
            ignored += status.Problems.Count - told.Count + status.Conflicts.Count - ConflictsOf(link, status).Count();
            shown.Add((link, told));
        }

        _ignored = ignored;
        _problems.Show(shown);

        // A link that goes with another folder since then must not get the paths of the one before.
        if (Exclusions.Any(line => !_host.Links.Any(line.IsAbout)))
        {
            Exclusions = [];
        }

        AllowActions();
    }

    // The list to confirm is the one of what was ticked. News of a round does not take it away.
    private void OnTicked()
    {
        Exclusions = [];
        AllowActions();
    }

    private void AllowActions()
    {
        ExcludeCommand.NotifyCanExecuteChanged();
        IgnoreCommand.NotifyCanExecuteChanged();
    }

    private IEnumerable<ProblemNode> ReadTicked() => Problems.SelectMany(node => node.ReadTicked());

    [RelayCommand(CanExecute = nameof(CanExclude))]
    private async Task ExcludeAsync()
    {
        (Done, Notice) = (string.Empty, string.Empty);
        var planner = new ExclusionPlanner(_host);
        var (lines, told) = (new List<ExclusionLine>(), string.Empty);
        try
        {
            foreach (var node in ReadTicked().ToList())
            {
                if (Find(node.Link) is not { } link)
                {
                    continue;
                }

                var (line, other) = await planner.PlanAsync(link, node).ConfigureAwait(true);
                if (line is not null)
                {
                    lines.Add(line);
                }
                else if (told.Length == 0)
                {
                    told = UserText.Of("review.excludeOther", node.Path, other ?? string.Empty);
                }
            }
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            (lines, told) = ([], ProblemText.Of(exception));
        }

        (Exclusions, Notice) = (lines, told);
    }

    [RelayCommand]
    private void KeepSynchronising() => Exclusions = [];

    [RelayCommand]
    private async Task ConfirmExclusionAsync()
    {
        var wanted = Exclusions;
        var told = string.Empty;
        (Exclusions, IsExcluding) = ([], true);
        AllowActions();
        try
        {
            foreach (var chosen in wanted.GroupBy(line => line.Link, StringComparer.Ordinal))
            {
                var (problem, found) = await _host.ExcludeAsync(chosen.Key, [], [], new FilterChange([.. chosen.SelectMany(line => line.Filters)], [])).ConfigureAwait(true);
                if (problem is not null)
                {
                    told = ProblemText.Of(problem);
                }
                else if (found.Files > 0)
                {
                    _questions.Enqueue((chosen.Key, found));
                }
            }
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            told = ProblemText.Of(exception);
        }

        if (!HasLeftover)
        {
            AskAboutLeftover(string.Empty);
        }

        IsExcluding = false;
        Show();
        Notice = told;
    }

    private void AskAboutLeftover(string told)
    {
        Done = told;
        Leftover = _questions.TryDequeue(out var next) ? new LeftoverViewModel(_host, next.Link, next.Found, AskAboutLeftover) : null;
    }

    [RelayCommand(CanExecute = nameof(HasTicked))]
    private Task IgnoreAsync() => IgnoreAllOfAsync([.. ReadTicked()]);

    [RelayCommand]
    private Task IgnoreAllAsync() => IgnoreAllOfAsync([.. Problems]);

    private Task IgnoreAllOfAsync(IReadOnlyList<ProblemNode> nodes) => TellFailureAsync(async () =>
    {
        foreach (var chosen in nodes.GroupBy(node => node.Link, StringComparer.Ordinal))
        {
            await _host.IgnoreAsync(chosen.Key, [.. chosen.SelectMany(node => node.ReadProblems()).Select(IgnoredProblem.Of)]).ConfigureAwait(true);
        }
    });

    [RelayCommand]
    private Task StopIgnoringAsync() => TellFailureAsync(_host.StopIgnoringAsync);

    [RelayCommand]
    private Task OpenAsync(ProblemNode node) => Find(node.Link) is { Profile: var profile }
        ? _desk.OpenFolderAsync(PlaceOf(profile.Folder, node))
        : Task.CompletedTask;

    private static string PlaceOf(string folder, ProblemNode node)
    {
        var path = node.IsFolder ? node.Path : node.Path[..Math.Max(node.Path.LastIndexOf('/'), 0)];
        return path.Length == 0 ? folder : Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
    }

    private async Task TellFailureAsync(Func<Task> action)
    {
        string told;
        try
        {
            await action().ConfigureAwait(true);
            told = string.Empty;
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            told = ProblemText.Of(exception);
        }

        Show();
        (Notice, Done) = (told, string.Empty);
    }

    private static bool IsOf(ISyncLink link, string name) => string.Equals(link.Name, name, StringComparison.Ordinal);
}
