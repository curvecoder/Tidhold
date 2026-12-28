using Tidhold.Server.Settings;

namespace Tidhold.Server.Files;

/// <summary>Settings of the trash (ADR 0019).</summary>
[AppliesAtOnce]
internal sealed class TrashOptions
{
    public const string SectionName = "Tidhold:Trash";

    /// <summary>Shortest time between two passes of the purge: a shorter one would only keep the database busy.</summary>
    public static readonly TimeSpan MinimumPurgeInterval = TimeSpan.FromMinutes(1);

    /// <summary>Days a deleted entry stays in the trash before it is deleted for good.</summary>
    public int RetentionDays { get; init; } = 30;

    /// <summary>Time between two passes that delete the expired entries.</summary>
    [ReadAtStart]
    [WaitedFor]
    public TimeSpan PurgeInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Most entries the trash lists, newest first.</summary>
    public int MaximumListedItems { get; init; } = 1000;

    /// <summary>Expired entries a pass of the purge reads from the database at a time.</summary>
    public int PurgeBatchSize { get; init; } = 500;
}
