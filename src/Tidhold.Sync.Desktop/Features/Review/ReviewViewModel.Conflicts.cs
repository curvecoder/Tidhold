using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>A linked folder whose conflicts are ended together, or all of them.</summary>
/// <param name="Link">Name of the link, or null for all.</param>
/// <param name="Label">What is shown.</param>
public sealed record ConflictScope(string? Link, string Label);

/// <summary>What the user does with many conflicts at once (ADR 0079).</summary>
public sealed partial class ReviewViewModel
{
    /// <summary>The folders that hold conflicts, after all of them together.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScopes))]
    public partial IReadOnlyList<ConflictScope> Scopes { get; private set; } = [];

    public bool HasScopes => Scopes.Count > 2;

    [ObservableProperty]
    public partial ConflictScope? ChosenScope { get; set; }

    /// <summary>Whether there is more than one conflict to end. Those of a protected folder cannot be.</summary>
    public bool HasManyConflicts => Conflicts.Count(row => !row.IsLocked) > 1;

    /// <summary>What is asked before anything is done, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingConflicts))]
    public partial string ConflictQuestion { get; private set; } = string.Empty;

    /// <summary>What becomes of the other versions.</summary>
    [ObservableProperty]
    public partial string ConflictDetail { get; private set; } = string.Empty;

    public bool IsConfirmingConflicts => ConflictQuestion.Length > 0;

    /// <summary>Whether what the user confirmed is being applied.</summary>
    [ObservableProperty]
    public partial bool IsEnding { get; private set; }

    // What the question is about. A conflict that comes before the answer was not in its number.
    private (ConflictChoice Choice, HashSet<(string Link, string Path)> Rows) _asked = (ConflictChoice.Both, []);

    // The files as they were then: one that arrives before the answer is not what the user decided about.
    private Dictionary<string, IReadOnlyDictionary<string, string>?> _seen = new(StringComparer.Ordinal);

    [RelayCommand]
    private void AskAboutConflicts(ConflictChoice choice)
    {
        (Done, Notice) = (string.Empty, string.Empty);
        _asked = (choice, ReadChosen().Select(row => (row.Link, row.Path)).ToHashSet());
        _seen = _asked.Rows.Select(row => row.Link).Distinct(StringComparer.Ordinal).ToDictionary(link => link, link => Find(link)?.Settled?.ConflictStamps, StringComparer.Ordinal);
        ConflictQuestion = UserText.Of(choice switch
        {
            ConflictChoice.Original => "review.endAllOriginal",
            ConflictChoice.Copy => "review.endAllCopy",
            _ => "review.endAllBoth",
        }, _asked.Rows.Count);
        ConflictDetail = UserText.Of(choice == ConflictChoice.Both ? "review.endAllBothDetail" : "review.endAllDetail");
    }

    [RelayCommand]
    private void CancelConflicts() => ConflictQuestion = string.Empty;

    [RelayCommand]
    private async Task ConfirmConflictsAsync()
    {
        var chosen = ReadChosen().Where(row => _asked.Rows.Contains((row.Link, row.Path))).ToList();
        var left = 0;
        (ConflictQuestion, IsEnding) = (string.Empty, true);
        Show();
        try
        {
            foreach (var held in chosen.GroupBy(row => row.Link, StringComparer.Ordinal))
            {
                List<string> paths = [.. held.Select(row => row.Path)];
                var kept = await _host.EndConflictsAsync(held.Key, paths, _asked.Choice, _seen.GetValueOrDefault(held.Key)).ConfigureAwait(true);
                left += kept.Count;
                Decide(held.Key, paths.Except(kept, StringComparer.Ordinal));
            }

            Done = left == 0 ? UserText.Of("review.endedAll", chosen.Count) : string.Empty;
            Notice = left switch
            {
                0 => string.Empty,
                1 => UserText.Of("review.endedOne", chosen.Count),
                _ => UserText.Of("review.endedSome", left, chosen.Count),
            };
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Notice = ProblemText.Of(exception);
        }

        IsEnding = false;
        Show();
    }

    // Without one that is being ended alone: its answer was already given.
    private List<ConflictRow> ReadChosen() =>
        [.. Conflicts.Where(row => !row.IsLocked && !_ending.Contains((row.Link, row.Path)) && (ChosenScope?.Link is not { } link || string.Equals(row.Link, link, StringComparison.Ordinal)))];

    // The number in the question is that of the folder that was chosen.
    partial void OnChosenScopeChanged(ConflictScope? value) => ConflictQuestion = string.Empty;

    // Without those whose two versions the user wants to keep.
    private static IEnumerable<string> ConflictsOf(ISyncLink link, SyncStatus status) =>
        link.Profile.Ignored.Count == 0 ? status.Conflicts : status.Conflicts.Where(path => !link.Profile.Ignored.Contains(IgnoredProblem.OfConflict(path)));

    private void ShowScopes()
    {
        var names = Conflicts.Where(row => !row.IsLocked).Select(row => row.Link).Distinct(StringComparer.Ordinal);
        List<ConflictScope> scopes = [new ConflictScope(null, UserText.Of("review.endAllFolders")), .. names.Select(name => new ConflictScope(name, Find(name)?.Profile.Folder ?? name))];
        if (scopes.SequenceEqual(Scopes))
        {
            return;
        }

        var before = ChosenScope;
        Scopes = scopes;
        ChosenScope = scopes.Find(scope => scope == before) ?? scopes[0];
    }
}
