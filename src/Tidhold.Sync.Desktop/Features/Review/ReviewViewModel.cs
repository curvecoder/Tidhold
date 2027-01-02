using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>A file kept twice, because both sides changed it.</summary>
/// <param name="Link">Link of the folder that holds it.</param>
/// <param name="Path">Path of the version set aside.</param>
/// <param name="Name">Name of the file.</param>
/// <param name="Copy">Name of the version set aside.</param>
/// <param name="Icon">Icon of its kind.</param>
public sealed record ConflictRow(string Link, string Path, string Name, string Copy, IconKind Icon)
{
    /// <summary>Whether neither version may go for now: Tidhold would put it back.</summary>
    public bool IsLocked { get; init; }

    /// <summary>Whether the user may choose: not while a first choice is being applied.</summary>
    public bool IsReady { get; init; } = true;
}

/// <summary>What becomes of an answer about deletions, from the click to the end of the round that took it.</summary>
public sealed partial class DeletionWork : ObservableObject
{
    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    /// <summary>Part of the deletions that is done.</summary>
    [ObservableProperty]
    public partial double Percent { get; private set; }

    /// <summary>Whether that part is known.</summary>
    [ObservableProperty]
    public partial bool IsCounted { get; private set; }

    internal void Show(ISyncLink link)
    {
        if (link.Answering is not { } answer)
        {
            return;
        }

        // The deletions of a round come after its other files. Once they are done, the round still has to write its state.
        var isTaken = link.Status is { State: SyncState.Working } status && ReferenceEquals(status.Answered, answer);
        var deletions = isTaken ? link.ReadDeletions() : null;
        if (isTaken && IsCounted && deletions is null)
        {
            return;
        }

        IsCounted = deletions is { Done: > 0 };
        Percent = deletions is { } far ? 100.0 * far.Done / far.Total : 0;
        Text = deletions switch
        {
            { Done: > 0 } counted => UserText.Of("review.workDeleted", counted.Done, counted.Total),
            _ when !isTaken => UserText.Of("review.workWaits"),
            { } when link.ReadProgress() is { IsDeleting: false } => UserText.Of("review.workTransfers"),
            _ => UserText.Of("review.workStarts"),
        };
    }
}

/// <summary>Deletions that wait for an answer (ADR 0063).</summary>
/// <param name="Link">Link of the folder.</param>
/// <param name="Count">How many.</param>
/// <param name="Text">The number, in the language of the interface.</param>
/// <param name="Folder">The folder when there are several, or empty.</param>
/// <param name="Places">Which files and folders are gone, and from which side, or empty.</param>
/// <param name="Detail">What the user should know before choosing.</param>
/// <param name="PutBack">Text of the button that sends or downloads them again.</param>
/// <param name="LeaveOut">Text of the button that keeps them where they are.</param>
/// <param name="CanLeaveOut">Whether that button is offered.</param>
public sealed record DeletionRow(string Link, int Count, string Text, string Folder, string Places, string Detail, string PutBack, string LeaveOut, bool CanLeaveOut)
{
    /// <summary>What this line is about, which the answer goes with.</summary>
    internal PendingDeletions? Pending { get; init; }

    /// <summary>Whether an earlier answer did not cover them all.</summary>
    internal bool IsAgain { get; init; }

    /// <summary>Whether they can be deleted on the other side too. Tidhold keeps the files of a protected folder.</summary>
    public bool CanDelete => Pending is not { IsProtected: true };

    /// <summary>Text of the button that deletes them on the other side.</summary>
    public string Agree { get; init; } = string.Empty;

    public IconKind Icon => CanDelete ? IconKind.Trash : IconKind.Folder;

    /// <summary>What becomes of the answer, or null as long as there is none.</summary>
    public DeletionWork? Work { get; init; }

    /// <summary>Whether the user may choose. Once is enough: the answer stays until it is applied.</summary>
    public bool IsWaiting => Work is null;

    public bool HasFolder => Folder.Length > 0;

    public bool HasPlaces => Places.Length > 0;
}

/// <summary>What waits for the user: deletions to answer for, conflicts, and files left alone.</summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;

    // What the user decided since the last round of a link. The next one tells what is left.
    private readonly Dictionary<string, (SyncStatus Status, HashSet<string> Paths)> _decided = new(StringComparer.Ordinal);

    // Conflicts whose answer is being applied. It may wait for another work of the folder.
    private readonly HashSet<(string Link, string Path)> _ending = [];

    // The conflict the notice is about. Once it is settled, the notice has nothing to say.
    private (string Link, string Path)? _noticed;

    private readonly Dictionary<string, DeletionWork> _works = new(StringComparer.Ordinal);

    private readonly ProblemTree _problems;

    internal ReviewViewModel(ISyncHost host, IDesk desk)
    {
        _host = host;
        _desk = desk;
        _problems = new ProblemTree(OnTicked);
        Show();
    }

    public ObservableCollection<ConflictRow> Conflicts { get; } = [];

    /// <summary>The files left alone, by folder.</summary>
    public ObservableCollection<ProblemNode> Problems => _problems.Nodes;

    public ObservableCollection<DeletionRow> Deletions { get; } = [];

    /// <summary>Told when a conflict could not be ended.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    public bool HasDeletions => Deletions.Count > 0;

    public bool HasConflicts => Conflicts.Count > 0;

    public bool HasProblems => Problems.Count > 0;

    public bool IsEmpty => !HasDeletions && !HasConflicts && !HasProblems && !HasIgnored && !HasLeftover;

    /// <summary>Number of things to look at, for the side bar.</summary>
    public int Count => Choices + _problems.Count;

    /// <summary>Number of those that stay as they are until the user chooses. The files left alone ask for no answer.</summary>
    internal int Choices => Conflicts.Count + Deletions.Count(row => row.IsWaiting);

    internal void Show()
    {
        // Nothing waits for a link that is paused. While a round runs, the list of the last one stays.
        var waiting = _host.Links.Where(link => link.Settled is not null).Select(link => (Link: link, Status: link.Settled ?? throw new InvalidOperationException("Only settled links are kept."))).ToList();
        Replace(Deletions, waiting.Where(each => each.Status.Deletions > 0).Select(each => Known(RowOf(each.Link, each.Status))));
        Replace(Conflicts, waiting.SelectMany(each => ConflictsOf(each.Link, each.Status).Where(path => !IsDecided(each.Link, each.Status, path)).Select(path => RowOf(each.Link, path) with { IsLocked = each.Status.Locked.Holds(path), IsReady = !IsEnding && !_ending.Contains((each.Link.Name, path)) })));
        ShowProblems(waiting);
        ShowScopes();
        var isPassed = _noticed is { } noticed && !Conflicts.Any(row => (row.Link, row.Path) == noticed);
        Notice = waiting.Count > 0 && !isPassed ? Notice : string.Empty;
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Follows the answers at work.</summary>
    internal void ShowProgress()
    {
        foreach (var link in _host.Links)
        {
            if (_works.TryGetValue(link.Name, out var work))
            {
                work.Show(link);
            }
        }
    }

    [RelayCommand]
    private Task KeepCopyAsync(ConflictRow row) => EndAsync(row, keepCopy: true);

    [RelayCommand]
    private Task KeepOriginalAsync(ConflictRow row) => EndAsync(row, keepCopy: false);

    [RelayCommand]
    private Task KeepBothAsync(ConflictRow row) => IsEnding || _ending.Contains((row.Link, row.Path)) ? Task.CompletedTask : TellFailureAsync(() => _host.IgnoreAsync(row.Link, [IgnoredProblem.OfConflict(row.Path)]));

    [RelayCommand]
    private Task ShowInFolderAsync(ConflictRow row) => Find(row.Link) is { Profile: var profile }
        ? _desk.OpenFolderAsync(Path.GetDirectoryName(Path.Combine(profile.Folder, row.Path.Replace('/', Path.DirectorySeparatorChar))) ?? profile.Folder)
        : Task.CompletedTask;

    [RelayCommand]
    private void AgreeToDeletions(DeletionRow row) => Answer(row, DeletionChoice.DeleteToo);

    [RelayCommand]
    private void PutBack(DeletionRow row) => Answer(row, DeletionChoice.PutBack);

    [RelayCommand]
    private void LeaveOut(DeletionRow row) => Answer(row, DeletionChoice.LeaveOut);

    private void Answer(DeletionRow row, DeletionChoice choice)
    {
        _host.Answer(row.Link, new DeletionAnswer(choice, row.Count, row.Pending));
        Show();
    }

    private ISyncLink? Find(string name) => _host.Links.FirstOrDefault(link => string.Equals(link.Name, name, StringComparison.Ordinal));

    private bool IsDecided(ISyncLink link, SyncStatus status, string path) =>
        _decided.TryGetValue(link.Name, out var decided) && ReferenceEquals(decided.Status, status) && decided.Paths.Contains(path);

    private void Decide(string name, params IEnumerable<string> ended)
    {
        if (Find(name)?.Settled is { } status)
        {
            var paths = _decided.TryGetValue(name, out var decided) && ReferenceEquals(decided.Status, status) ? decided.Paths : new HashSet<string>(StringComparer.Ordinal);
            paths.UnionWith(ended);
            _decided[name] = (status, paths);
        }

        Show();
    }

    private async Task EndAsync(ConflictRow row, bool keepCopy)
    {
        if (IsEnding || !_ending.Add((row.Link, row.Path)))
        {
            return;
        }

        Show();
        try
        {
            var isEnded = await _host.EndConflictAsync(row.Link, row.Path, keepCopy).ConfigureAwait(true);
            if (isEnded)
            {
                // What is said of another conflict stays true.
                Notice = _noticed is { } noticed && noticed != (row.Link, row.Path) ? Notice : string.Empty;
                Decide(row.Link, row.Path);
            }
            else
            {
                Tell(row, "review.changedMeanwhile");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Tell(row, "review.inUse");
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // The place of the original is now a folder, for instance.
            Tell(row, "review.changedMeanwhile");
        }
        finally
        {
            _ending.Remove((row.Link, row.Path));
        }

        Show();
    }

    private void Tell(ConflictRow row, string key)
    {
        Notice = UserText.Of(key, row.Name);
        _noticed = (row.Link, row.Path);
    }

    // A new notice is about something else, until it is told which conflict it is about.
    partial void OnNoticeChanged(string value) => _noticed = null;

    private DeletionRow RowOf(ISyncLink link, SyncStatus status)
    {
        var (putBack, leaveOut) = TextsOf(status.Pending);

        // It is said for as long as the question stays the same, not only until the next round.
        var isAgain = status.Answered is not null
            || Deletions.Any(shown => shown.IsAgain && string.Equals(shown.Link, link.Name, StringComparison.Ordinal) && shown.Count == status.Deletions && AreSame(shown.Pending, status.Pending));
        return new DeletionRow(
            link.Name,
            status.Deletions,
            UserText.Of((status.Pending, link.Answering) switch
            {
                ({ IsProtected: true }, _) => "review.protected",
                ({ Kind: PendingKind.OnlyHere }, _) => "review.onlyHere",
                (_, null) => "review.deletions",
                _ => "review.deletionsAnswered",
            }, status.Deletions, UserText.OfSize(status.Pending?.Bytes ?? 0)),
            _host.Links.Count > 1 ? link.Profile.Folder : string.Empty,
            PlacesOf(status.Pending),
            UserText.Of((status.Pending, isAgain) switch
            {
                ({ IsProtected: true }, true) => "review.protectedAgain",
                ({ IsProtected: true }, _) => "review.protectedDetail",
                ({ Kind: PendingKind.OnlyHere }, true) => "review.onlyHereAgain",
                ({ Kind: PendingKind.OnlyHere }, _) => "review.onlyHereDetail",
                (_, true) => "review.askedAgain",
                _ => "review.deletionsDetail",
            }),
            UserText.Of(putBack),
            UserText.Of(leaveOut),
            status.Pending is { CanLeaveOut: true })
        {
            Pending = status.Pending,
            Agree = UserText.Of(status.Pending is { Kind: PendingKind.OnlyHere } ? "review.agreeOnlyHere" : "review.agree"),
            IsAgain = isAgain,
            Work = WorkOf(link),
        };
    }

    private DeletionWork? WorkOf(ISyncLink link)
    {
        if (link.Answering is null)
        {
            _works.Remove(link.Name);
            return null;
        }

        if (!_works.TryGetValue(link.Name, out var work))
        {
            _works[link.Name] = work = new DeletionWork();
        }

        work.Show(link);
        return work;
    }

    // A round finds the same deletions again, in a list of its own.
    private DeletionRow Known(DeletionRow row) =>
        Deletions.FirstOrDefault(shown => shown with { Pending = row.Pending } == row && AreSame(shown.Pending, row.Pending)) ?? row;

    private static bool AreSame(PendingDeletions? one, PendingDeletions? other) =>
        ReferenceEquals(one, other) || (one is not null && other is not null && one with { Places = other.Places, PlacesInTidhold = other.PlacesInTidhold } == other && one.Places.SequenceEqual(other.Places, StringComparer.Ordinal) && one.PlacesInTidhold.SequenceEqual(other.PlacesInTidhold, StringComparer.Ordinal));

    // The texts of the side that lost the files.
    private static (string PutBack, string LeaveOut) TextsOf(PendingDeletions? pending) => pending switch
    {
        { IsProtected: true } => ("review.putBackProtected", "review.leaveOutProtected"),
        { Kind: PendingKind.OnlyHere } => ("review.putBackOnlyHere", "review.leaveOutOnlyHere"),
        { LostInTidhold: var lost } when lost == pending.Count => ("review.putBackInTidhold", "review.leaveOutInTidhold"),
        { LostInTidhold: 0 } => ("review.putBackHere", "review.leaveOutHere"),
        _ => ("review.putBackBoth", "review.leaveOutBoth"),
    };

    // Which files are gone, and from which side. Both sides may have lost some: each then has its line and its number.
    private static string PlacesOf(PendingDeletions? pending)
    {
        if (pending is not { Places.Count: > 0 })
        {
            return string.Empty;
        }

        if (pending.Kind != PendingKind.Deletions)
        {
            return UserText.Of(pending.IsProtected ? "review.protectedPlaces" : "review.onlyHerePlaces", NamesOf(pending.TakeFirstPlaces(), pending.Places.Count));
        }

        return string.Join(Environment.NewLine, pending.ReadSides().Select(side => UserText.Of(side.IsTidhold ? "review.lostInTidhold" : "review.lostHere", side.Count, NamesOf(side.First, side.Places))));
    }

    private static string NamesOf(IReadOnlyList<string> first, int all)
    {
        var names = string.Join(", ", first);
        var others = all - first.Count;
        return others switch
        {
            <= 0 => names,
            1 => UserText.Of("review.andOther", names),
            _ => UserText.Of("review.andOthers", names, others),
        };
    }

    private static ConflictRow RowOf(ISyncLink link, string path)
    {
        var name = NameOf(ConflictName.OriginalOf(path) ?? path);
        return new ConflictRow(link.Name, path, name, NameOf(path), IconCatalog.OfFile(name));
    }

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    // The same rows keep their place: replaced at each round, a button would vanish under the pointer.
    private static void Replace<T>(ObservableCollection<T> rows, IEnumerable<T> next)
    {
        var wanted = next.ToList();
        if (rows.SequenceEqual(wanted))
        {
            return;
        }

        rows.Clear();
        wanted.ForEach(rows.Add);
    }
}
