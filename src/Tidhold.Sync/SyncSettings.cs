namespace Tidhold.Sync;

/// <summary>Settings of the engine, the same for the desktop application and for tidhold-sync.</summary>
internal sealed record SyncSettings
{
    /// <summary>
    /// Folder of the state of the links, or empty for the usual one. Changed by hand, the state must be moved too: without
    /// it, the links stop rather than start again from nothing.
    /// </summary>
    public string StateFolder { get; init; } = string.Empty;

    /// <summary>Length from which the journal of the application starts a new file. The one before is kept.</summary>
    public long JournalBytes { get; init; } = 1024 * 1024;

    /// <summary>
    /// Names left alone on the computer, separated by <c>|</c> and compared without case. <c>*</c> stands for any characters.
    /// </summary>
    public string IgnoredNames { get; init; } = "~$*|~*.tmp|.~lock.*#|*.part|*.crdownload|Thumbs.db|desktop.ini|.DS_Store|._*|.directory";

    /// <summary>Time a file must stay unchanged before it is sent, so that one being written is not sent half done.</summary>
    public TimeSpan SettleTime { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Time between two rounds when nothing signals a change.</summary>
    public TimeSpan RoundInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Time between two readings of the whole folder. In between, only the places the system told of are read again.
    /// </summary>
    public TimeSpan FullScanInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>
    /// How many times longer than the last comparison the synchronisation rests before the next one, so that a large folder
    /// does not keep the computer busy. 0 for no rest.
    /// </summary>
    public int RestFactor { get; init; } = 10;

    /// <summary>
    /// Longest rest while changes go on. The rest doubles each time a change comes during it, up to this one. A synchronisation
    /// asked for by hand does not wait.
    /// </summary>
    public TimeSpan MaximumRest { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Longest rest between two rounds that only send or receive what changed, without comparing both sides whole. A file
    /// that never stops changing waits up to <see cref="MaximumRest"/>, without holding the others back.
    /// </summary>
    public TimeSpan MaximumDirectRest { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Time between two full listings of the server, which find what was changed on its disk outside Tidhold.</summary>
    public TimeSpan FullListingInterval { get; init; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Changed folders listed one by one. Above it, the whole server is listed in one request, or so many requests would
    /// reach the limit of the server.
    /// </summary>
    public int MaximumFolderListings { get; init; } = 20;

    /// <summary>Time to wait after a failure of the network or of the server.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Time between two looks at what the other computers of the account leave out of the same folders.</summary>
    public TimeSpan ChoicesInterval { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Time without a byte after which a request to the server is given up.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Time after which a connection is made again, so that a new address of the server is noticed.</summary>
    public TimeSpan ConnectionLifetime { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Length from which a file is sent in parts, so that a cut does not lose what was sent.</summary>
    public long PartsFromBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>Buffer of the copies between the disk and the network, in bytes.</summary>
    public int TransferBufferBytes { get; init; } = 128 * 1024;

    /// <summary>Most entries one round may delete on one side without a person's agreement.</summary>
    public int MaximumDeletions { get; init; } = 500;

    /// <summary>Largest share of the known entries one round may delete on one side, in percent.</summary>
    public int MaximumDeletedPercent { get; init; } = 50;

    /// <summary>Deletions below which that share is not looked at.</summary>
    public int MinimumDeletionsForPercent { get; init; } = 10;

    /// <summary>Most files and folders that may be left out at once, when deletions wait for an answer.</summary>
    public int MaximumPlacesLeftOut { get; init; } = 100;

    /// <summary>Time over which the speed of the transfers is measured.</summary>
    public TimeSpan SpeedWindow { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Time between two lines of progress of tidhold-sync.</summary>
    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Time between two updates of the progress in the window.</summary>
    public TimeSpan RefreshInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Language of the application, such as <c>fr</c>, or empty for the one of the system.</summary>
    public string Language { get; init; } = string.Empty;

    /// <summary>Whether the application looks for its updates by itself.</summary>
    public bool CheckUpdates { get; init; } = true;

    /// <summary>Folder of the published files of the last version. Only what the release key signed is used from it.</summary>
    public string UpdateAddress { get; init; } = "https://github.com/curvecoder/Tidhold/releases/latest/download/";

    /// <summary>Time between two searches for an update.</summary>
    public TimeSpan UpdateInterval { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Last changes kept to be shown.</summary>
    public int RecentChanges { get; init; } = 50;

    /// <summary>
    /// Whether the graphics card draws the window. Without it, the application takes about half the memory. Read at the start.
    /// </summary>
    public bool UseGraphicsCard { get; init; }

    /// <summary>Whether the first page of the application shows them.</summary>
    public bool ShowRecentChanges { get; init; } = true;

    /// <summary>Whether Tidhold keeps the linked folders and the settings of this computer, to find them again (ADR 0082).</summary>
    public bool KeepComputerInTidhold { get; init; } = true;

    /// <summary>Days the files replaced or deleted by the synchronisation stay in the trash of the folder.</summary>
    public int TrashDays { get; init; } = 30;

    /// <summary>Why the settings cannot be used, or null. The message names the setting.</summary>
    public string? FindProblem()
    {
        (bool IsValid, string Rule)[] rules =
        [
            (StateFolder.Length == 0 || Path.IsPathFullyQualified(StateFolder), $"{nameof(StateFolder)} must be a full path"),
            (Language.Length == 0 || Languages.Contains(Language, StringComparer.OrdinalIgnoreCase), $"{nameof(Language)} must be one of {string.Join(", ", Languages)}, or empty"),
            (SettleTime >= TimeSpan.Zero, $"{nameof(SettleTime)} cannot be negative"),
            (RoundInterval >= MinimumInterval, $"{nameof(RoundInterval)} must be at least {MinimumInterval}"),
            (FullScanInterval >= MinimumInterval, $"{nameof(FullScanInterval)} must be at least {MinimumInterval}"),
            (RestFactor is >= 0 and <= 1000, $"{nameof(RestFactor)} must be between 0 and 1000"),
            (MaximumRest >= TimeSpan.Zero && MaximumRest <= MaximumTimer, $"{nameof(MaximumRest)} must be between zero and {MaximumTimer}"),
            (MaximumDirectRest >= TimeSpan.Zero && MaximumDirectRest <= MaximumTimer, $"{nameof(MaximumDirectRest)} must be between zero and {MaximumTimer}"),
            (FullListingInterval >= RoundInterval, $"{nameof(FullListingInterval)} cannot be shorter than {nameof(RoundInterval)}"),
            (MaximumFolderListings >= 1, $"{nameof(MaximumFolderListings)} must be at least 1"),
            (RetryDelay >= MinimumInterval, $"{nameof(RetryDelay)} must be at least {MinimumInterval}"),
            (ChoicesInterval >= MinimumInterval && ChoicesInterval <= MaximumTimer, $"{nameof(ChoicesInterval)} must be between {MinimumInterval} and {MaximumTimer}"),
            (RequestTimeout >= MinimumInterval, $"{nameof(RequestTimeout)} must be at least {MinimumInterval}"),
            (ConnectionLifetime >= MinimumInterval, $"{nameof(ConnectionLifetime)} must be at least {MinimumInterval}"),
            (PartsFromBytes >= MinimumPartBytes, $"{nameof(PartsFromBytes)} must be at least {MinimumPartBytes}"),
            (TransferBufferBytes is >= 4096 and <= 16777216, $"{nameof(TransferBufferBytes)} must be between 4096 and 16777216"),
            (MaximumDeletions >= 1, $"{nameof(MaximumDeletions)} must be at least 1"),
            (MaximumPlacesLeftOut >= 1, $"{nameof(MaximumPlacesLeftOut)} must be at least 1"),
            (MaximumDeletedPercent is >= 1 and <= 100, $"{nameof(MaximumDeletedPercent)} must be between 1 and 100"),
            (MinimumDeletionsForPercent >= 1, $"{nameof(MinimumDeletionsForPercent)} must be at least 1"),
            (SpeedWindow >= MinimumInterval, $"{nameof(SpeedWindow)} must be at least {MinimumInterval}"),
            (ProgressInterval >= MinimumInterval, $"{nameof(ProgressInterval)} must be at least {MinimumInterval}"),
            (RefreshInterval > TimeSpan.Zero && RefreshInterval <= MaximumTimer, $"{nameof(RefreshInterval)} must be longer than zero, and at most {MaximumTimer}"),
            (RecentChanges >= 1, $"{nameof(RecentChanges)} must be at least 1"),
            (JournalBytes >= MinimumPartBytes, $"{nameof(JournalBytes)} must be at least {MinimumPartBytes}"),
            (Uri.TryCreate(UpdateAddress, UriKind.Absolute, out var updates) && string.Equals(updates.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal), $"{nameof(UpdateAddress)} must be an https address"),
            (UpdateInterval >= MinimumUpdateInterval && UpdateInterval <= MaximumTimer, $"{nameof(UpdateInterval)} must be between {MinimumUpdateInterval} and {MaximumTimer}"),
            (TrashDays >= 1, $"{nameof(TrashDays)} must be at least 1"),
        ];
        return rules.Where(rule => !rule.IsValid).Select(rule => $"The setting {rule.Rule}.").FirstOrDefault();
    }

    /// <summary>
    /// Time a running application has to show its window when it is started again. Read before the settings, which only the
    /// first one uses.
    /// </summary>
    public static readonly TimeSpan InstanceAnswerTime = TimeSpan.FromSeconds(1);

    // Those of the texts of the application.
    private static readonly string[] Languages = ["en", "fr"];

    private const long MinimumPartBytes = 65536;

    // The timers of the window count milliseconds up to 2147483647.
    private static readonly TimeSpan MaximumTimer = TimeSpan.FromDays(24);

    private static readonly TimeSpan MinimumUpdateInterval = TimeSpan.FromHours(1);

    private static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(5);
}
