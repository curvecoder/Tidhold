using Tidhold.Server.Settings;

namespace Tidhold.Server.Sync;

/// <summary>Settings of folder synchronisation (ADR 0059).</summary>
[AppliesAtOnce]
internal sealed class SyncOptions
{
    public const string SectionName = "Tidhold:Sync";

    /// <summary>A shorter interval would only keep the network busy.</summary>
    public static readonly TimeSpan MinimumKeepAliveInterval = TimeSpan.FromSeconds(1);

    /// <summary>Below it, an upload could be deleted while its client waits to try again.</summary>
    public static readonly TimeSpan MinimumPendingUploadLifetime = TimeSpan.FromHours(1);

    /// <summary>Whether <c>/dav-sync/</c> is served. It also needs WebDAV, whose app passwords it signs in with.</summary>
    [ReadAtStart]
    public bool Enabled { get; init; } = true;

    /// <summary>Days the journal of changes is kept. A client away for longer reads the whole folder again.</summary>
    public int JournalRetentionDays { get; init; } = 90;

    /// <summary>Most lines the journal keeps for one account. A client further behind reads the whole folder again.</summary>
    public int MaximumJournalLines { get; init; } = 100000;

    /// <summary>Most changes one answer holds. A client asks again until none is left.</summary>
    public int MaximumChangesPerAnswer { get; init; } = 1000;

    /// <summary>
    /// Full listings one account may run at once, and as many comparisons of the content of a file. More are refused with 429.
    /// </summary>
    public int MaximumConcurrentListings { get; init; } = 2;

    /// <summary>
    /// Entries a full listing describes before it sends them. More make it a little faster and take more memory.
    /// </summary>
    public int EntriesReadAtOnce { get; init; } = 1000;

    /// <summary>Open streams of changes one account may hold at once. More are refused with 429.</summary>
    public int MaximumStreamsPerAccount { get; init; } = 20;

    /// <summary>Time between two empty events that keep an idle stream open through the proxies.</summary>
    public TimeSpan KeepAliveInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Time after which the server ends a stream. The client opens another one.</summary>
    public TimeSpan StreamLifetime { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Largest part of a file sent in parts, in bytes. A cut loses at most one part.</summary>
    public long MaximumPartBytes { get; init; } = 32L * 1024 * 1024;

    /// <summary>Files one account may have half sent at once. More are refused with 429.</summary>
    public int MaximumPendingUploads { get; init; } = 20;

    /// <summary>Computers of one account whose exclusions are kept for its other computers. The one silent for longest goes first.</summary>
    public int MaximumChoicesPerAccount { get; init; } = 50;

    /// <summary>Most bytes the exclusions of one computer may take for one folder. More are refused.</summary>
    public int MaximumChoicesBytes { get; init; } = 256 * 1024;

    /// <summary>Computers of one account whose folders and settings are kept. The one silent for longest goes first.</summary>
    public int MaximumComputersPerAccount { get; init; } = 20;

    /// <summary>Most bytes the folders and settings of one computer may take. More are refused.</summary>
    public int MaximumComputerBytes { get; init; } = 1024 * 1024;

    /// <summary>Days the exclusions, the folders and the settings of a computer are kept after its last word.</summary>
    public int ChoicesRetentionDays { get; init; } = 365;

    /// <summary>Time after its last part when an upload left unfinished is deleted.</summary>
    public TimeSpan PendingUploadLifetime { get; init; } = TimeSpan.FromDays(3);
}
