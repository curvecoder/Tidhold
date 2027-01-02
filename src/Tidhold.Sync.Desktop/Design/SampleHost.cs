using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Design;

/// <summary>A synchronisation that never runs, with the family of the user guide. The pages show it as they would a real one.</summary>
internal sealed class SampleHost : ISyncHost, IDesk, IAppUpdates
{
    private const long Megabyte = 1024 * 1024;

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

    public SyncStatus? Status { get; set; } = new(
        SyncState.HasProblems, [new SyncProblem("Papiers/Contrat.docx", string.Empty, SyncProblemKind.DiskRefuses)], LastSuccess: At(14, 32))
    {
        Conflicts = ["Budget familial (conflict PC 2026-12-26 11-05-12).ods"],
    };

    public string? Failure => null;

    public bool IsPaused { get; init; }

    public SyncProgress? Progress { get; set; }

    /// <summary>What the last finished round told, when it is not the one of <see cref="Status"/>.</summary>
    public SyncStatus? Settled { get; set; }

    public DeletionProgress? Deletions { get; set; }

    public DateTimeOffset? WaitsUntil { get; set; }

    public IReadOnlyList<SyncChange> Changes { get; set; } =
    [
        new(SyncAction.Upload, "Budget familial.ods", string.Empty, At(14, 32)),
        new(SyncAction.Download, "Vacances/Plage.jpg", string.Empty, At(14, 28)),
        new(SyncAction.Download, "Papiers/Assurance.pdf", string.Empty, At(11, 5)),
        new(SyncAction.Upload, "Papiers/Lettre.docx", string.Empty, At(10, 47)),
        new(SyncAction.DeleteLocal, "Notes.txt", string.Empty, At(9, 12)),
    ];

    /// <summary>Folders added to the main one.</summary>
    public IReadOnlyList<ISyncLink> Added { get; init; } = [];

    /// <summary>A folder and a file with places of their own.</summary>
    public static IReadOnlyList<ISyncLink> SeveralFolders =>
    [
        new SampleLink("photos", ProfileOf(OtherDisk("Photos")) with { RemoteFolder = "Photos", ExcludedFolders = ["Brouillons"], Filters = [new ExclusionFilter(IsFolder: false, "*.tmp"), new ExclusionFilter(IsFolder: true, "Exports")] }, new SyncStatus(SyncState.UpToDate, [], LastSuccess: At(14, 31))),
        new SampleLink("keys", ProfileOf(Home("Documents")) with { Files = ["Mots de passe.kdbx"] }, new SyncStatus(SyncState.UpToDate, [], LastSuccess: At(14, 30))),
    ];

    /// <summary>Two folders that send at the same time, a large file and many small ones, and one that is compared.</summary>
    public static IReadOnlyList<SampleLink> SeveralMoving =>
    [
        new("videos", ProfileOf(OtherDisk("Vidéos")) with { RemoteFolder = "Vidéos" }, new SyncStatus(SyncState.Working, [], LastSuccess: Now))
        {
            Progress = new SyncProgress(2, 9, 2048 * Megabyte, 9216 * Megabyte, "Vacances/Film de la plage.mp4", IsUpload: true, 310 * Megabyte, 742 * Megabyte, 18 * Megabyte, new TimeSpan(0, 7, 0)),
        },
        new("photos", ProfileOf(OtherDisk("Photos")) with { RemoteFolder = "Photos" }, new SyncStatus(SyncState.Working, [], LastSuccess: Now))
        {
            Progress = new SyncProgress(1310, 4200, 640 * Megabyte, 2150 * Megabyte, "2026/Anniversaire.jpg", IsUpload: true, Megabyte, 3 * Megabyte, 6 * Megabyte, new TimeSpan(0, 5, 0)),
        },
        new("papers", ProfileOf(Home("Documents")) with { RemoteFolder = "Papiers" }, new SyncStatus(SyncState.Working, [], LastSuccess: Now)),
    ];

    public IReadOnlyList<ISyncLink> Links => ReadLinks();

    public SyncSettings Settings { get; set; } = new();

    public bool IsWaitingForTrash { get; set; }

    public void StopTrash() => IsWaitingForTrash = false;

    public string StateFolder => Home("AppData", "Local", "tidhold-sync");

    public string HomeFolder => Home();

    public bool StartsWithSession { get; set; } = true;

    public string Version => "1.0.0";

    public bool CanUpdate { get; init; } = true;

    public string? ReadyVersion { get; init; }

    public bool IsReachable { get; init; } = true;

    public Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken, string remoteFolder = "", FirstComparison first = FirstComparison.KeepsBoth, IReadOnlyList<ComputerChoices>? taken = null)
    {
        (First, Taken) = (first, taken);
        return Task.FromResult<LinkProblem?>(null);
    }

    /// <summary>The exclusions of other computers taken with the last folder that was linked, or null when nothing was connected.</summary>
    public IReadOnlyList<ComputerChoices>? Taken { get; private set; }

    /// <summary>Who is right in the last folder that was linked.</summary>
    public FirstComparison First { get; private set; }

    public Task PauseAsync(string? link = null) => Task.CompletedTask;

    public Task ResumeAsync(string? link = null) => Task.CompletedTask;

    public void Synchronise()
    {
        // A sample has nothing to synchronise.
    }

    /// <summary>What the user answered last about deletions.</summary>
    public DeletionAnswer? Answered { get; set; }

    public void Answer(string link, DeletionAnswer answer) => Answered = answer;

    /// <summary>What becomes of a conflict ended alone.</summary>
    public Task<bool> Ending { get; set; } = Task.FromResult(true);

    /// <summary>The conflicts ended alone, with the version that stays.</summary>
    public IList<(string Path, bool KeepCopy)> EndedAlone { get; } = [];

    public Task<bool> EndConflictAsync(string link, string path, bool keepCopy)
    {
        EndedAlone.Add((path, keepCopy));
        return Ending;
    }

    /// <summary>The link whose folder was taken back.</summary>
    public string? TakenBack { get; private set; }

    public Task TakeFolderBackAsync(string link)
    {
        TakenBack = link;
        return Task.CompletedTask;
    }

    /// <summary>What the other computers of the account leave out.</summary>
    public IReadOnlyList<ComputerChoices> Choices { get; init; } = [];

    /// <summary>Another computer of the family.</summary>
    public static ComputerChoices OtherChoices { get; } = new(
        new Guid(1, 0, 0, new byte[8]), "PC-BUREAU", IsCommon: false, Now, ["Archives", "Films", "Vacances/Vidéos"], [new ExclusionFilter(IsFolder: false, "*.tmp"), new ExclusionFilter(IsFolder: true, "node_modules")])
    { SeenAt = Now };

    /// <summary>What the user decided about them.</summary>
    public (string Link, DateTimeOffset SeenAt, bool? HasSame)? KeptChoices { get; private set; }

    public Task<IReadOnlyList<ComputerChoices>> ReadChoicesAsync(string server, string userName, string password, string remoteFolder, CancellationToken cancellationToken) => Task.FromResult(Choices);

    public Task<IReadOnlyList<ComputerChoices>?> ReadChoicesAsync(string remoteFolder, Guid? share, CancellationToken cancellationToken)
    {
        AskedChoices = remoteFolder;
        return Task.FromResult(HasNoChoices ? null : Choices);
    }

    /// <summary>The folder whose exclusions were asked for last.</summary>
    public string? AskedChoices { get; private set; }

    /// <summary>Whether the server cannot tell what the computers leave out.</summary>
    public bool HasNoChoices { get; init; }

    public Task KeepChoicesAsync(string link, DateTimeOffset seenAt, bool? hasSame)
    {
        KeptChoices = (link, seenAt, hasSame);
        return Task.CompletedTask;
    }

    public DateTimeOffset? SavedAt { get; init; } = Now;

    public bool? IsSaved { get; init; } = true;

    public Task KeepComputerAsync(bool isKept)
    {
        Settings = new SyncSettings { KeepComputerInTidhold = isKept };
        return Task.CompletedTask;
    }

    /// <summary>A computer of the family before it was installed anew.</summary>
    public static SavedComputer FormerComputer { get; } = new(
        new Guid(3, 0, 0, new byte[8]), "PC-BUREAU", Now,
        [
            new SavedFolder(Home("Tidhold"), string.Empty) { Excluded = ["Archives"] },
            new SavedFolder(OtherDisk("Photos"), "Photos") { Excluded = ["Brouillons"], Filters = [new ExclusionFilter(IsFolder: false, "*.tmp")] },
        ],
        new SavedSettings("fr", 200, 30, UseGraphicsCard: false, ShowRecentChanges: true));

    /// <summary>The computers Tidhold keeps, or null when the server cannot tell.</summary>
    public IReadOnlyList<SavedComputer>? Computers { get; set; } = [FormerComputer];

    /// <summary>What the server waits for before it tells them.</summary>
    public Task Reading { get; init; } = Task.CompletedTask;

    public async Task<(IReadOnlyList<SavedComputer>? Computers, LinkProblem? Problem)> ReadComputersAsync(string server, string userName, string password, CancellationToken cancellationToken)
    {
        await Reading.ConfigureAwait(true);
        return (Computers, null);
    }

    /// <summary>What goes wrong while the folders are linked, or null.</summary>
    public Exception? RestoreFailure { get; init; }

    /// <summary>The computer Tidhold was asked to forget.</summary>
    public Guid? Forgotten { get; private set; }

    /// <summary>What the server waits for before it forgets one.</summary>
    public Task Forgetting { get; init; } = Task.CompletedTask;

    public Task ForgetComputerAsync(string server, string userName, string password, Guid id, CancellationToken cancellationToken)
    {
        Forgotten = id;
        return Forgetting;
    }

    /// <summary>The folders that were linked again, and the settings taken with them.</summary>
    public (IReadOnlyList<SavedFolder> Folders, SavedSettings? Settings, string UserName, IReadOnlyList<SavedFolder> LeftAside)? Restored { get; private set; }

    /// <summary>Those that could not be.</summary>
    public IReadOnlyList<NotRestored> NotRestored { get; init; } = [];

    public Task<(LinkProblem? Problem, IReadOnlyList<NotRestored> Left)> RestoreAsync(
        string server, string userName, string password, IReadOnlyList<SavedFolder> folders, SavedSettings? settings, CancellationToken cancellationToken, IReadOnlyList<SavedFolder>? leftAside = null)
    {
        Restored = (folders, settings, userName, leftAside ?? []);
        return RestoreFailure is { } failure
            ? Task.FromException<(LinkProblem?, IReadOnlyList<NotRestored>)>(failure)
            : Task.FromResult<(LinkProblem?, IReadOnlyList<NotRestored>)>((null, NotRestored));
    }

    /// <summary>The conflicts that were ended at once.</summary>
    public (string Link, IReadOnlyList<string> Paths, ConflictChoice Choice)? Ended { get; private set; }

    /// <summary>What their files were when the user was asked.</summary>
    public IReadOnlyDictionary<string, string>? Seen { get; private set; }

    /// <summary>Conflicts that cannot be ended, as when a program holds the file open.</summary>
    public IReadOnlyList<string> Busy { get; init; } = [];

    public Task<IReadOnlyList<string>> EndConflictsAsync(string link, IReadOnlyList<string> paths, ConflictChoice choice, IReadOnlyDictionary<string, string>? seen = null)
    {
        (Ended, Seen) = ((link, paths, choice), seen);
        Ignored = choice == ConflictChoice.Both ? [.. Ignored, .. paths.Select(IgnoredProblem.OfConflict)] : Ignored;
        return Task.FromResult<IReadOnlyList<string>>([.. paths.Intersect(Busy, StringComparer.Ordinal)]);
    }

    /// <summary>What Tidhold holds, instead of the sample folders.</summary>
    public IReadOnlyList<KnownEntry>? InTidhold { get; init; }

    public Task<IReadOnlyList<KnownEntry>> ListAsync(string link, string folder) => InTidhold is null ? ListSample(link, folder) : Task.FromResult<IReadOnlyList<KnownEntry>>(
        [.. InTidhold.Where(entry => string.Equals(entry.Path[..Math.Max(entry.Path.LastIndexOf('/'), 0)], folder, StringComparison.Ordinal))]);

    private static Task<IReadOnlyList<KnownEntry>> ListSample(string link, string folder) => Task.FromResult<IReadOnlyList<KnownEntry>>(folder switch
    {
        "" when string.Equals(link, "photos", StringComparison.Ordinal) =>
            [new KnownEntry("2025", IsFolder: true), new KnownEntry("2026", IsFolder: true), new KnownEntry("Brouillons", IsFolder: true), new KnownEntry("Couverture.jpg", IsFolder: false)],
        "" => [new KnownEntry("Archives", IsFolder: true), new KnownEntry("Papiers", IsFolder: true), new KnownEntry("Photos", IsFolder: true), new KnownEntry("Budget familial.ods", IsFolder: false)],
        "Photos" => [new KnownEntry("Photos/2025", IsFolder: true), new KnownEntry("Photos/2026", IsFolder: true)],
        "2026" => [new KnownEntry("2026/Vacances", IsFolder: true), new KnownEntry("2026/Anniversaire.jpg", IsFolder: false)],
        _ => [],
    });

    public Task<IReadOnlyList<KnownEntry>> BrowseAsync(string folder, Guid? share, CancellationToken cancellationToken) =>
        share is null ? ListAsync(SyncProfile.DefaultName, folder) : Task.FromResult<IReadOnlyList<KnownEntry>>([.. SharedEntries.Where(_ => folder.Length == 0)]);

    private static readonly KnownEntry[] SharedEntries = [new("Desserts", IsFolder: true), new("Tarte aux pommes.docx", IsFolder: false)];

    /// <summary>What Paul shares: a folder to read, and a file to change.</summary>
    public IReadOnlyList<RemoteShare> Shares { get; init; } =
    [
        new(new Guid("5f0c2a3e-0c1c-4a53-9c1b-6a2c6f1d0001"), "Recettes", "Paul Martin", IsReadOnly: true, IsFile: false),
        new(new Guid("5f0c2a3e-0c1c-4a53-9c1b-6a2c6f1d0002"), "Courses.txt", "Paul Martin", IsReadOnly: false, IsFile: true),
    ];

    public Task<IReadOnlyList<RemoteShare>> ReadSharesAsync(CancellationToken cancellationToken) => Task.FromResult(Shares);

    /// <summary>What the folders of the computer hold beside what Tidhold has.</summary>
    public IReadOnlyList<KnownEntry> OnComputer { get; init; } = [];

    /// <summary>What the disk waits for before it answers.</summary>
    public Task Disk { get; set; } = Task.CompletedTask;

    public async Task<IReadOnlyList<KnownEntry>> ReadFolderAsync(string root, string path, SyncSettings settings)
    {
        await Disk.ConfigureAwait(true);
        return [.. OnComputer.Where(entry => string.Equals(entry.Path[..Math.Max(entry.Path.LastIndexOf('/'), 0)], path, StringComparison.Ordinal))];
    }

    /// <summary>What was last linked or changed.</summary>
    public FolderPair? Linked { get; private set; }

    public Task<LinkProblem?> AddAsync(FolderPair pair, CancellationToken cancellationToken) => LinkAsync(pair);

    public Task<LinkProblem?> ChangeAsync(string link, FolderPair pair, CancellationToken cancellationToken) => LinkAsync(pair);

    public Task<LinkProblem?> RemoveAsync(string link) => Task.FromResult<LinkProblem?>(null);

    /// <summary>What the last change of the choices leaves out.</summary>
    public IReadOnlyList<string>? LeftOut { get; private set; }

    /// <summary>The filters the last change gave, or null.</summary>
    public FilterChange? Filters { get; private set; }

    /// <summary>What the last change decided about the other computers, or null.</summary>
    public ChoicesDecision? Decision { get; private set; }

    /// <summary>What an exclusion waits for.</summary>
    public Task Excluding { get; init; } = Task.CompletedTask;

    public async Task<(LinkProblem? Problem, LeftOutEntries Found)> ExcludeAsync(string link, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack, FilterChange? filters = null, ChoicesDecision? decision = null)
    {
        Decision = decision;
        (LeftOut, Filters) = (leftOut, filters);
        await Excluding.ConfigureAwait(true);
        return (null, StillThere);
    }

    /// <summary>What the user asked no more news of.</summary>
    public IReadOnlyList<IgnoredProblem> Ignored { get; private set; } = [];

    public Task IgnoreAsync(string link, IReadOnlyList<IgnoredProblem> problems)
    {
        Ignored = [.. Ignored, .. problems];
        return Task.CompletedTask;
    }

    public Task StopIgnoringAsync()
    {
        Ignored = [];
        return Task.CompletedTask;
    }

    /// <summary>What Tidhold still holds of what is left out.</summary>
    public LeftOutEntries StillThere { get; init; } = LeftOutEntries.None;

    /// <summary>What was put in the trash of Tidhold, or null.</summary>
    public LeftOutEntries? Trashed { get; private set; }

    /// <summary>What the server waits for before it answers.</summary>
    public Task<int> Trash { get; init; } = Task.FromResult(0);

    public Task<int> TrashLeftOutAsync(string link, LeftOutEntries found, Action<int> onProgress, CancellationToken cancellationToken)
    {
        Trashed = found;
        onProgress(found.Files / 3);
        return Trash.WaitAsync(cancellationToken);
    }

    public Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken) => Task.FromResult<LinkProblem?>(null);

    public Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken) => Task.FromResult<LinkProblem?>(null);

    public Task ChooseLanguageAsync(string language) => Task.CompletedTask;

    public Task<LinkProblem?> LimitDeletionsAsync(int maximum, int percent)
    {
        Settings = new SyncSettings { MaximumDeletions = maximum, MaximumDeletedPercent = percent };
        return Task.FromResult<LinkProblem?>(null);
    }

    /// <summary>What a setting waits for before it is kept. It is not kept when that fails.</summary>
    public Task Keeping { get; set; } = Task.CompletedTask;

    public async Task UseGraphicsCardAsync(bool isUsed)
    {
        await Keeping.ConfigureAwait(true);
        Settings = new SyncSettings { UseGraphicsCard = isUsed };
    }

    public Task ShowRecentChangesAsync(bool isShown)
    {
        Settings = new SyncSettings { ShowRecentChanges = isShown };
        return Task.CompletedTask;
    }

    public Task<LinkProblem?> DisconnectAsync() => Task.FromResult<LinkProblem?>(null);

    public Task<string?> PickFolderAsync(string title) => Task.FromResult(OnComputer.Count > 0 ? Home("Documents") : null);

    public Task<string?> PickFileAsync(string title) => Task.FromResult<string?>(null);

    /// <summary>The folder opened last.</summary>
    public string? Opened { get; private set; }

    public Task OpenFolderAsync(string folder)
    {
        Opened = folder;
        return Task.CompletedTask;
    }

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

    /// <summary>A folder outside the home, written as this system writes it: the names of the rows are read from the path.</summary>
    public static string OtherDisk(string name) => OperatingSystem.IsWindows() ? "D:\\" + name : "/mnt/disk/" + name;

    public static string Home(params string[] names) =>
        OperatingSystem.IsWindows() ? string.Join('\\', ["C:", "Users", "Camille", .. names]) : string.Join('/', ["/home/camille", .. names]);

    private Task<LinkProblem?> LinkAsync(FolderPair pair)
    {
        Linked = pair;
        return Task.FromResult<LinkProblem?>(null);
    }

    /// <summary>False once the main folder was removed.</summary>
    public bool HasMainFolder { get; init; } = true;

    private IReadOnlyList<ISyncLink> ReadLinks() => Profile is null || !HasMainFolder
        ? Added
        : [new SampleLink(SyncProfile.DefaultName, Profile with { Ignored = Ignored }, Status) { IsPaused = IsPaused, Changes = Changes, Progress = Progress, WaitsUntil = WaitsUntil, Settled = Settled, Offers = Choices, Deletions = Deletions, Answering = Answered }, .. Added];

    private static SyncProfile ProfileOf(string folder) => new(new UriBuilder(Uri.UriSchemeHttps, "cloud.example.org").Uri, "camille", folder, "PC") { Main = SyncProfile.DefaultName };

    private static DateTimeOffset At(int hour, int minute) => new(2026, 12, 26, hour, minute, 0, TimeSpan.Zero);
}
