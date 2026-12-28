using Tidhold.Server.Settings;

namespace Tidhold.Server.Previews;

/// <summary>Settings of the thumbnails (section <c>Tidhold:Thumbnails</c>, ADR 0011).</summary>
internal sealed class ThumbnailsOptions
{
    public const string SectionName = "Tidhold:Thumbnails";

    /// <summary>Largest width and height of a thumbnail, in pixels. Smaller images are not enlarged.</summary>
    public int Size { get; init; } = 256;

    /// <summary>WebP quality of the thumbnails, from 1 to 100.</summary>
    public int Quality { get; init; } = 75;

    /// <summary>File name extensions the interface asks thumbnails for. Other files keep their icon.</summary>
    public string[] Extensions { get; set; } = [];

    /// <summary>libvips loaders allowed to read a source. Libvips picks the loader from the content, whatever the name.</summary>
    public string[] Loaders { get; set; } = [];

    /// <summary>Largest source file read for a thumbnail, in bytes.</summary>
    public long SourceMaximumBytes { get; init; } = 104_857_600;

    /// <summary>
    /// Largest source image read for a thumbnail, in pixels (width times height), checked before decoding. Progressive JPEG,
    /// interlaced PNG and some TIFF are decoded whole, about 3 bytes per pixel, so this bounds the memory of one thumbnail.
    /// </summary>
    public long MaximumPixels { get; init; } = 40_000_000;

    /// <summary>Largest thumbnail kept from the thumbnail process, in bytes. Anything larger is refused (ADR 0018).</summary>
    public long OutputMaximumBytes { get; init; } = 1_048_576;

    /// <summary>Thumbnails made at once.</summary>
    public int MaximumConcurrent { get; init; } = 1;

    /// <summary>Requests that may wait for a thumbnail. Beyond it the server answers 503 and the file keeps its icon.</summary>
    public int MaximumWaiting { get; init; } = 64;

    /// <summary>Time a client is asked to wait when every thumbnail slot is busy.</summary>
    public TimeSpan BusyRetryAfter { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Full path of a program that runs the thumbnail process inside a sandbox (deploy/thumbnails/tidhold-thumbnail). It gets
    /// the server program and its arguments. Empty runs the thumbnail process directly, still apart from the server.
    /// </summary>
    public string SandboxCommand { get; init; } = "";

    /// <summary>Time the thumbnail process of one image may take before it is stopped and the file keeps its icon.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Threads libvips uses for one image.</summary>
    public int LibvipsThreads { get; init; } = 1;

    /// <summary>Size the thumbnail cache is trimmed to, oldest first, in bytes.</summary>
    public long CacheMaximumBytes { get; init; } = 1_073_741_824;

    /// <summary>Time between two trims of the cache.</summary>
    [WaitedFor]
    public TimeSpan CacheTrimInterval { get; init; } = TimeSpan.FromHours(1);
}
