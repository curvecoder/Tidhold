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
public sealed record ConflictRow(string Link, string Path, string Name, string Copy, IconKind Icon);

/// <summary>A file left alone.</summary>
/// <param name="Name">Name of the file.</param>
/// <param name="Folder">Folder that holds it, or empty at the top.</param>
/// <param name="Icon">Icon of its kind.</param>
/// <param name="Reason">Why, in the language of the interface.</param>
/// <param name="Detail">The words of the server or of the system.</param>
public sealed record ProblemRow(string Name, string Folder, IconKind Icon, string Reason, string Detail)
{
    public bool HasFolder => Folder.Length > 0;
}

/// <summary>Deletions that wait for an answer (ADR 0063).</summary>
/// <param name="Link">Link of the folder.</param>
/// <param name="Count">How many.</param>
/// <param name="Text">The number, in the language of the interface.</param>
/// <param name="Folder">The folder when there are several, or empty.</param>
/// <param name="Places">Which files and folders are gone, and from which side, or empty.</param>
/// <param name="PutBack">Text of the button that sends or downloads them again.</param>
/// <param name="LeaveOut">Text of the button that keeps them where they are.</param>
/// <param name="CanLeaveOut">Whether that button is offered.</param>
public sealed record DeletionRow(string Link, int Count, string Text, string Folder, string Places, string PutBack, string LeaveOut, bool CanLeaveOut)
{
    /// <summary>What this line is about, which the answer goes with.</summary>
    internal PendingDeletions? Pending { get; init; }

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

    internal ReviewViewModel(ISyncHost host, IDesk desk)
    {
        _host = host;
        _desk = desk;
        Show();
    }

    public ObservableCollection<ConflictRow> Conflicts { get; } = [];

    public ObservableCollection<ProblemRow> Problems { get; } = [];

    public ObservableCollection<DeletionRow> Deletions { get; } = [];

    /// <summary>Told when a conflict could not be ended.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    public bool HasDeletions => Deletions.Count > 0;

    public bool HasConflicts => Conflicts.Count > 0;

    public bool HasProblems => Problems.Count > 0;

    public bool IsEmpty => !HasDeletions && !HasConflicts && !HasProblems;

    /// <summary>Number of things to look at, for the side bar.</summary>
    public int Count => Conflicts.Count + Problems.Count + Deletions.Count;

    internal void Show()
    {
        // Nothing waits for a link that is paused. While a round runs, the list of the last one stays.
        var waiting = _host.Links.Where(link => link.Settled is not null).Select(link => (Link: link, Status: link.Settled ?? throw new InvalidOperationException("Only settled links are kept."))).ToList();
        Replace(Deletions, waiting.Where(each => each.Status.Deletions > 0 && !IsDecided(each.Link, each.Status, string.Empty)).Select(each => RowOf(each.Link, each.Status)));
        Replace(Conflicts, waiting.SelectMany(each => each.Status.Conflicts.Where(path => !IsDecided(each.Link, each.Status, path)).Select(path => RowOf(each.Link, path))));
        Replace(Problems, waiting.SelectMany(each => each.Status.Problems.Select(problem => RowOf(each.Link, problem))));
        Notice = waiting.Count > 0 ? Notice : string.Empty;
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private Task KeepCopyAsync(ConflictRow row) => EndAsync(row, keepCopy: true);

    [RelayCommand]
    private Task KeepOriginalAsync(ConflictRow row) => EndAsync(row, keepCopy: false);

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
        Decide(row.Link, string.Empty);
    }

    private ISyncLink? Find(string name) => _host.Links.FirstOrDefault(link => string.Equals(link.Name, name, StringComparison.Ordinal));

    private bool IsDecided(ISyncLink link, SyncStatus status, string path) =>
        _decided.TryGetValue(link.Name, out var decided) && ReferenceEquals(decided.Status, status) && decided.Paths.Contains(path);

    private void Decide(string name, string path)
    {
        if (Find(name)?.Settled is { } status)
        {
            var paths = _decided.TryGetValue(name, out var decided) && ReferenceEquals(decided.Status, status) ? decided.Paths : new HashSet<string>(StringComparer.Ordinal);
            paths.Add(path);
            _decided[name] = (status, paths);
        }

        Show();
    }

    private async Task EndAsync(ConflictRow row, bool keepCopy)
    {
        try
        {
            var isEnded = await _host.EndConflictAsync(row.Link, row.Path, keepCopy).ConfigureAwait(true);
            Notice = isEnded ? string.Empty : UserText.Of("review.changedMeanwhile", row.Name);
            if (isEnded)
            {
                Decide(row.Link, row.Path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Notice = UserText.Of("review.inUse", row.Name);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // The place of the original is now a folder, for instance.
            Notice = UserText.Of("review.changedMeanwhile", row.Name);
        }
    }

    private DeletionRow RowOf(ISyncLink link, SyncStatus status)
    {
        var (lost, putBack, leaveOut) = TextsOf(status.Pending);
        var places = status.Pending is { Places.Count: > 0 } pending ? UserText.Of(lost, NamesOf(pending)) : string.Empty;
        return new DeletionRow(
            link.Name,
            status.Deletions,
            UserText.Of("review.deletions", status.Deletions),
            _host.Links.Count > 1 ? link.Profile.Folder : string.Empty,
            places,
            UserText.Of(putBack),
            UserText.Of(leaveOut),
            status.Pending is { CanLeaveOut: true })
        {
            Pending = status.Pending,
        };
    }

    // The texts of the side that lost the files.
    private static (string Lost, string PutBack, string LeaveOut) TextsOf(PendingDeletions? pending) => pending switch
    {
        { LostInTidhold: var lost } when lost == pending.Count => ("review.lostInTidhold", "review.putBackInTidhold", "review.leaveOutInTidhold"),
        { LostInTidhold: 0 } => ("review.lostHere", "review.putBackHere", "review.leaveOutHere"),
        _ => ("review.lostBoth", "review.putBackBoth", "review.leaveOutBoth"),
    };

    private static string NamesOf(PendingDeletions pending)
    {
        var first = pending.TakeFirstPlaces();
        var names = string.Join(", ", first);
        var others = pending.Places.Count - first.Count;
        return others > 0 ? UserText.Of("review.andOthers", names, others) : names;
    }

    private static ConflictRow RowOf(ISyncLink link, string path)
    {
        var name = NameOf(ConflictName.OriginalOf(path) ?? path);
        return new ConflictRow(link.Name, path, name, NameOf(path), IconCatalog.OfFile(name));
    }

    private static ProblemRow RowOf(ISyncLink link, SyncProblem problem)
    {
        var path = AllLinks.PathIn(link.Profile, problem.Path);
        var name = NameOf(path);
        var folder = path.Length > name.Length ? path[..^(name.Length + 1)] : string.Empty;
        var kind = problem.Kind.ToString();
        var detail = problem.Kind is SyncProblemKind.CannotBeHeld or SyncProblemKind.ReadOnly ? string.Empty : problem.Reason;
        return new ProblemRow(name, folder, IconCatalog.OfFile(name), UserText.Of("reason." + char.ToLowerInvariant(kind[0]) + kind[1..]), detail);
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
