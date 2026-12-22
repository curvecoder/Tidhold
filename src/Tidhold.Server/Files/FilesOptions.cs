namespace Tidhold.Server.Files;

/// <summary>Rules and limits of the files users keep in their homes (ADR 0008).</summary>
internal sealed class FilesOptions
{
    public const string SectionName = "Tidhold:Files";

    /// <summary>Refuse names that Windows or SMB shares refuse, so that data can move to any disk.</summary>
    public bool PortableNames { get; init; } = true;

    /// <summary>Longest path inside a home, in characters.</summary>
    public int MaximumPathLength { get; init; } = 1024;

    /// <summary>Folder of the first storage location, relative to the data directory or absolute.</summary>
    public string DefaultLocationFolder { get; init; } = "files";

    /// <summary>Name shown for the first storage location.</summary>
    public string DefaultLocationName { get; init; } = "Default";

    /// <summary>Largest file one upload may send, in bytes.</summary>
    public long MaximumUploadBytes { get; init; } = 10L * 1024 * 1024 * 1024;

    /// <summary>Size of the buffer that moves an upload from the network to the disk, in bytes.</summary>
    public int TransferBufferBytes { get; init; } = 80 * 1024;

    /// <summary>
    /// While an upload arrives, the server waits for the disk to hold each such number of bytes before it reads more, so a
    /// network faster than the disk does not fill the memory with pages waiting for it.
    /// </summary>
    public long FlushToDiskBytes { get; init; } = 8L * 1024 * 1024;

    /// <summary>While an upload arrives, the free space is checked again after each such number of bytes.</summary>
    public long FreeSpaceCheckBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Uploads one user may run at the same time. More are refused with 429.</summary>
    public int MaximumConcurrentUploadsPerUser { get; init; } = 4;

    /// <summary>Most entries one folder listing returns. The rest is left out and the listing says so.</summary>
    public int MaximumListingEntries { get; init; } = 10000;

    /// <summary>Name of the archive of a whole home, without the <c>.zip</c> extension. Other archives take the folder's name.</summary>
    public string HomeArchiveName { get; init; } = "Files";

    /// <summary>
    /// Compression of folder archives: <c>Fastest</c>, <c>Optimal</c>, <c>SmallestSize</c> or <c>NoCompression</c>. Photos and
    /// videos are already compressed, so <c>Fastest</c> spends little processor time for the same size.
    /// </summary>
    public System.IO.Compression.CompressionLevel ArchiveCompressionLevel { get; init; } = System.IO.Compression.CompressionLevel.Fastest;

    /// <summary>Longest name of a storage location.</summary>
    public int LocationNameMaximumLength { get; init; } = 64;
}
