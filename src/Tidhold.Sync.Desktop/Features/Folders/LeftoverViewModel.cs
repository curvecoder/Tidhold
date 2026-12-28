using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>Asks what becomes of the files Tidhold still holds once they are left out (ADR 0069).</summary>
public sealed partial class LeftoverViewModel : ObservableObject
{
    private readonly ISyncHost _host;
    private readonly string _link;
    private readonly LeftOutEntries _found;
    private readonly Action<string> _close;
    private CancellationTokenSource? _stop;

    /// <summary>Asks about what was found.</summary>
    /// <param name="host">The synchronisation.</param>
    /// <param name="link">Name of the link.</param>
    /// <param name="found">What Tidhold still holds.</param>
    /// <param name="close">Ends the question, with what to tell the user or nothing.</param>
    internal LeftoverViewModel(ISyncHost host, string link, LeftOutEntries found, Action<string> close)
    {
        (_host, _link, _found, _close) = (host, link, found, close);
        (Progress, Problem) = (string.Empty, string.Empty);
    }

    public string Question => UserText.Of("folders.leftover", _found.Files);

    /// <summary>The folder it is about, or empty when there is only one.</summary>
    public string Place => _host.Links.Count > 1 ? _host.Links.FirstOrDefault(link => string.Equals(link.Name, _link, StringComparison.Ordinal))?.Profile.Folder ?? string.Empty : string.Empty;

    public bool HasPlace => Place.Length > 0;

    /// <summary>Said when a file is nowhere else, or empty.</summary>
    public string Warning => _found.OnlyInTidhold > 0 ? UserText.Of("folders.leftoverOnly", _found.OnlyInTidhold) : string.Empty;

    public bool HasWarning => _found.OnlyInTidhold > 0;

    /// <summary>How many files are done, or empty before the user chose.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorking))]
    public partial string Progress { get; private set; }

    /// <summary>Share done, from 0 to 100.</summary>
    [ObservableProperty]
    public partial double Percent { get; private set; }

    public bool IsWorking => Progress.Length > 0;

    /// <summary>Why the last try ended before its end, or empty. The question stays, to go on with the rest.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; private set; }

    public bool HasProblem => Problem.Length > 0;

    [RelayCommand]
    private void Keep() => _close(string.Empty);

    [RelayCommand]
    private void Stop() => _stop?.Cancel();

    [RelayCommand]
    private async Task TrashAsync()
    {
        using var stop = new CancellationTokenSource();
        (_stop, Problem) = (stop, string.Empty);
        Show(0);
        try
        {
            var kept = await _host.TrashLeftOutAsync(_link, _found, done => ShowWhileWorking(stop, done), stop.Token).ConfigureAwait(true);
            _close(kept > 0 ? UserText.Of("folders.leftoverKept", _found.Files, kept) : UserText.Of("folders.leftoverDone", _found.Files));
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            Problem = ProblemText.Of(exception);
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user, or by the end of the application. What went is in the trash, and the question stays.
        }
        finally
        {
            (_stop, Progress) = (null, string.Empty);
        }
    }

    // The last news of a try may come after its end.
    private void ShowWhileWorking(CancellationTokenSource work, int done)
    {
        if (ReferenceEquals(work, _stop))
        {
            Show(done);
        }
    }

    private void Show(int done)
    {
        Progress = UserText.Of("folders.leftoverProgress", done, _found.Files);
        Percent = 100.0 * done / Math.Max(_found.Files, 1);
    }
}
