using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Design;

/// <summary>A synchronisation that never runs, with the family of the user guide. The pages show it as they would a real one.</summary>
internal sealed class SampleHost : ISyncHost, IDesk, IAppUpdates
{
    public static readonly DateTimeOffset Now = new(2026, 12, 26, 14, 33, 0, TimeSpan.Zero);

    public event EventHandler? Updated
    {
        add
        {
            // A sample never changes.
        }

        remove
        {
            // A sample never changes.
        }
    }

    public SyncProfile? Profile { get; init; } = new(new UriBuilder(Uri.UriSchemeHttps, "cloud.example.org").Uri, "camille", Home("Tidhold"), "PC") { ExcludedFolders = ["Archives"] };

    public SyncStatus? Status { get; init; } = new(
        SyncState.HasProblems, [new SyncProblem("Papiers/Contrat.docx", string.Empty, SyncProblemKind.DiskRefuses)], LastSuccess: At(14, 32))
    {
        Conflicts = ["Budget familial (conflict PC 2026-12-26 11-05-12).ods"],
    };

    public LinkProblem? Problem { get; init; }

    public string? Failure => null;

    public bool IsPaused { get; init; }

    public SyncProgress? Progress { get; init; }

    public IReadOnlyList<SyncChange> Changes { get; } =
    [
        new(SyncAction.Upload, "Budget familial.ods", string.Empty, At(14, 32)),
        new(SyncAction.Download, "Vacances/Plage.jpg", string.Empty, At(14, 28)),
        new(SyncAction.Download, "Papiers/Assurance.pdf", string.Empty, At(11, 5)),
        new(SyncAction.Upload, "Papiers/Lettre.docx", string.Empty, At(10, 47)),
        new(SyncAction.DeleteLocal, "Notes.txt", string.Empty, At(9, 12)),
    ];

    public IReadOnlyList<string> TopFolders { get; } = ["Archives", "Papiers", "Vacances"];

    public SyncSettings Settings { get; } = new();

    public string StateFolder => Home("AppData", "Local", "tidhold-sync");

    public string HomeFolder => Home();

    public bool StartsWithSession { get; set; } = true;

    public string Version => "1.0.0";

    public bool CanUpdate { get; init; } = true;

    public string? ReadyVersion { get; init; }

    public bool IsReachable { get; init; } = true;

    public SyncProgress? ReadProgress() => Progress;

    public Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken) => Task.FromResult<LinkProblem?>(null);

    public Task PauseAsync() => Task.CompletedTask;

    public Task ResumeAsync() => Task.CompletedTask;

    public void Synchronise()
    {
        // A sample has nothing to synchronise.
    }

    public void AgreeToDeletions(int count)
    {
        // A sample has nothing to delete.
    }

    public Task<bool> EndConflictAsync(string path, bool keepCopy) => Task.FromResult(true);

    public Task ExcludeAsync(IReadOnlyList<string> folders) => Task.CompletedTask;

    public Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken) => Task.FromResult<LinkProblem?>(null);

    public Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken) => Task.FromResult<LinkProblem?>(null);

    public Task ChooseLanguageAsync(string language) => Task.CompletedTask;

    public Task<LinkProblem?> DisconnectAsync() => Task.FromResult<LinkProblem?>(null);

    public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);

    public Task OpenFolderAsync(string folder) => Task.CompletedTask;

    public void ShowIn(string language)
    {
        // The previewer has its own language.
    }

    public void Quit()
    {
        // The previewer closes the view itself.
    }

    public Task<bool> CheckAsync(CancellationToken cancellationToken) => Task.FromResult(IsReachable);

    public bool HasFailed { get; private set; }

    public Task<bool> InstallAsync(CancellationToken cancellationToken)
    {
        HasFailed = true;
        return Task.FromResult(false);
    }

    public static string Home(params string[] names) => string.Join('\\', ["C:", "Users", "Camille", .. names]);

    private static DateTimeOffset At(int hour, int minute) => new(2026, 12, 26, hour, minute, 0, TimeSpan.Zero);
}
