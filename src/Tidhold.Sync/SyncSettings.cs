namespace Tidhold.Sync;

/// <summary>Settings of the engine, the same for the desktop application and for tidhold-sync.</summary>
internal sealed record SyncSettings
{
    /// <summary>
    /// Names left alone on the computer, separated by <c>|</c> and compared without case. <c>*</c> stands for any characters.
    /// </summary>
    public string IgnoredNames { get; init; } = "~$*|~*.tmp|.~lock.*#|*.part|*.crdownload|Thumbs.db|desktop.ini|.DS_Store|._*|.directory";

    /// <summary>Time a file must stay unchanged before it is sent, so that one being written is not sent half done.</summary>
    public TimeSpan SettleTime { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Time between two rounds when nothing signals a change.</summary>
    public TimeSpan RoundInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Time between two full listings of the server, which find what was changed on its disk outside Tidhold.</summary>
    public TimeSpan FullListingInterval { get; init; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Changed folders listed one by one. Above it, the whole server is listed in one request, or so many requests would
    /// reach the limit of the server.
    /// </summary>
    public int MaximumFolderListings { get; init; } = 20;

    /// <summary>Time to wait after a failure of the network or of the server.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);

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

    /// <summary>Days the files replaced or deleted by the synchronisation stay in the trash of the folder.</summary>
    public int TrashDays { get; init; } = 30;

    /// <summary>Why the settings cannot be used, or null. The message names the setting.</summary>
    public string? FindProblem()
    {
        (bool IsValid, string Rule)[] rules =
        [
            (SettleTime >= TimeSpan.Zero, $"{nameof(SettleTime)} cannot be negative"),
            (RoundInterval >= MinimumInterval, $"{nameof(RoundInterval)} must be at least {MinimumInterval}"),
            (FullListingInterval >= RoundInterval, $"{nameof(FullListingInterval)} cannot be shorter than {nameof(RoundInterval)}"),
            (MaximumFolderListings >= 1, $"{nameof(MaximumFolderListings)} must be at least 1"),
            (RetryDelay >= MinimumInterval, $"{nameof(RetryDelay)} must be at least {MinimumInterval}"),
            (RequestTimeout >= MinimumInterval, $"{nameof(RequestTimeout)} must be at least {MinimumInterval}"),
            (ConnectionLifetime >= MinimumInterval, $"{nameof(ConnectionLifetime)} must be at least {MinimumInterval}"),
            (PartsFromBytes >= MinimumPartBytes, $"{nameof(PartsFromBytes)} must be at least {MinimumPartBytes}"),
            (TransferBufferBytes is >= 4096 and <= 16777216, $"{nameof(TransferBufferBytes)} must be between 4096 and 16777216"),
            (MaximumDeletions >= 1, $"{nameof(MaximumDeletions)} must be at least 1"),
            (MaximumDeletedPercent is >= 1 and <= 100, $"{nameof(MaximumDeletedPercent)} must be between 1 and 100"),
            (MinimumDeletionsForPercent >= 1, $"{nameof(MinimumDeletionsForPercent)} must be at least 1"),
            (TrashDays >= 1, $"{nameof(TrashDays)} must be at least 1"),
        ];
        return rules.Where(rule => !rule.IsValid).Select(rule => $"The setting {rule.Rule}.").FirstOrDefault();
    }

    private const long MinimumPartBytes = 65536;

    private static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(5);
}
