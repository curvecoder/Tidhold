using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Features.Review;

/// <summary>A file kept twice, because both sides changed it.</summary>
/// <param name="Path">Path of the version set aside.</param>
/// <param name="Name">Name of the file.</param>
/// <param name="Copy">Name of the version set aside.</param>
/// <param name="Icon">Icon of its kind.</param>
public sealed record ConflictRow(string Path, string Name, string Copy, IconKind Icon);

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

/// <summary>What waits for the user: deletions to agree to, conflicts, and files left alone.</summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly IDesk _desk;

    internal ReviewViewModel(ISyncHost host, IDesk desk)
    {
        _host = host;
        _desk = desk;
        Show();
    }

    public ObservableCollection<ConflictRow> Conflicts { get; } = [];

    public ObservableCollection<ProblemRow> Problems { get; } = [];

    /// <summary>Deletions that wait for an agreement, or 0.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDeletions), nameof(DeletionsText), nameof(IsEmpty))]
    public partial int Deletions { get; private set; }

    /// <summary>Told when a conflict could not be ended.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    public bool HasDeletions => Deletions > 0;

    public string DeletionsText => UserText.Of("review.deletions", Deletions);

    public bool HasConflicts => Conflicts.Count > 0;

    public bool HasProblems => Problems.Count > 0;

    public bool IsEmpty => !HasDeletions && !HasConflicts && !HasProblems;

    /// <summary>Number of things to look at, for the side bar.</summary>
    public int Count => Conflicts.Count + Problems.Count + (HasDeletions ? 1 : 0);

    internal void Show()
    {
        // Nothing can be decided while no round runs, and what waited may be about another link.
        if (_host.IsPaused || _host.Profile is null)
        {
            Clear();
            return;
        }

        // A round that begins does not know yet what is left: the list of the last one stays.
        if (_host.Status is not { State: not SyncState.Working } status)
        {
            return;
        }

        Deletions = status.Deletions;
        Replace(Conflicts, status.Conflicts.Select(RowOf));
        Replace(Problems, status.Problems.Select(RowOf));
        OnPropertyChanged(string.Empty);
    }

    private void Clear()
    {
        (Deletions, Notice) = (0, string.Empty);
        Conflicts.Clear();
        Problems.Clear();
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private Task KeepCopyAsync(ConflictRow row) => EndAsync(row, keepCopy: true);

    [RelayCommand]
    private Task KeepOriginalAsync(ConflictRow row) => EndAsync(row, keepCopy: false);

    [RelayCommand]
    private Task ShowInFolderAsync(ConflictRow row) => _host.Profile is { } profile
        ? _desk.OpenFolderAsync(Path.GetDirectoryName(Path.Combine(profile.Folder, row.Path.Replace('/', Path.DirectorySeparatorChar))) ?? profile.Folder)
        : Task.CompletedTask;

    [RelayCommand]
    private void AgreeToDeletions()
    {
        _host.AgreeToDeletions(Deletions);
        Deletions = 0;
    }

    private async Task EndAsync(ConflictRow row, bool keepCopy)
    {
        try
        {
            var isEnded = await _host.EndConflictAsync(row.Path, keepCopy).ConfigureAwait(true);
            Notice = isEnded ? string.Empty : UserText.Of("review.changedMeanwhile", row.Name);
            if (isEnded)
            {
                Conflicts.Remove(row);
                OnPropertyChanged(string.Empty);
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

    private static ConflictRow RowOf(string path)
    {
        var name = NameOf(ConflictName.OriginalOf(path) ?? path);
        return new ConflictRow(path, name, NameOf(path), IconCatalog.OfFile(name));
    }

    private static ProblemRow RowOf(SyncProblem problem)
    {
        var name = NameOf(problem.Path);
        var folder = problem.Path.Length > name.Length ? problem.Path[..^(name.Length + 1)] : string.Empty;
        var kind = problem.Kind.ToString();
        var detail = problem.Kind == SyncProblemKind.CannotBeHeld ? string.Empty : problem.Reason;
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
