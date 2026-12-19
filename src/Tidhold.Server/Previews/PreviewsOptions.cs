namespace Tidhold.Server.Previews;

/// <summary>Settings of the document previews and of the preview cache (section <c>Tidhold:Previews</c>, ADR 0011).</summary>
internal sealed class PreviewsOptions
{
    public const string SectionName = "Tidhold:Previews";

    /// <summary>Extensions of files shown as they are, after checking that they are PDF.</summary>
    public string[] PdfExtensions { get; set; } = [];

    /// <summary>Extensions of documents converted to PDF by LibreOffice, when <see cref="LibreOfficePath"/> is set.</summary>
    public string[] ConvertedExtensions { get; set; } = [];

    /// <summary>Path of the LibreOffice program (<c>soffice</c>); empty turns conversions off.</summary>
    public string LibreOfficePath { get; init; } = string.Empty;

    /// <summary>Longest time a conversion may take before LibreOffice is stopped.</summary>
    public TimeSpan ConversionTimeout { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Conversions run at once; each LibreOffice costs 100 to 200 MB of memory.</summary>
    public int MaximumConcurrentConversions { get; init; } = 1;

    /// <summary>Requests that may wait for a conversion; beyond it the server answers 503.</summary>
    public int MaximumWaiting { get; init; } = 8;

    /// <summary>Time a client is asked to wait when every conversion slot is busy.</summary>
    public TimeSpan BusyRetryAfter { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Largest PDF kept from a conversion, in bytes: a small compressed spreadsheet can turn into a huge PDF.</summary>
    public long OutputMaximumBytes { get; init; } = 104_857_600;

    /// <summary>Largest document converted, in bytes.</summary>
    public long SourceMaximumBytes { get; init; } = 52_428_800;

    /// <summary>Folder of the preview cache (thumbnails and converted documents); empty means <c>cache</c> in the data directory.</summary>
    public string CacheDirectory { get; init; } = string.Empty;

    /// <summary>Size the cache of converted documents is trimmed to, oldest first, in bytes.</summary>
    public long CacheMaximumBytes { get; init; } = 1_073_741_824;
}
