namespace Tidhold.Server.Storage;

/// <summary>Where Tidhold keeps its database, thumbnails and the files of its users.</summary>
internal sealed class StorageOptions
{
    public const string SectionName = "Tidhold:Storage";

    public string DataDirectory { get; init; } = string.Empty;

    /// <summary>Below this free space on the disk of the data directory, readiness reports Degraded.</summary>
    public long MinimumFreeSpaceMegabytes { get; init; } = 1024;
}
