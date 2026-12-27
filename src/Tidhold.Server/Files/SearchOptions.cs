namespace Tidhold.Server.Files;

/// <summary>Search by name in the home and the shares (section <c>Tidhold:Search</c>, ADR 0030).</summary>
internal sealed class SearchOptions
{
    public const string SectionName = "Tidhold:Search";

    /// <summary>Shortest text searched. A shorter one would match most of the files and only cost disk reads.</summary>
    public int MinimumQueryLength { get; init; } = 2;

    /// <summary>Longest text searched. No file name is longer.</summary>
    public int MaximumQueryLength { get; init; } = 255;

    /// <summary>Results returned at most. The answer says when more were found.</summary>
    public int MaximumResults { get; init; } = 200;

    /// <summary>Files and folders read at most for one search, so that a large home cannot keep the disk busy.</summary>
    public int MaximumScannedEntries { get; init; } = 1000000;

    /// <summary>Searches one user may run at the same time. More are refused with 429.</summary>
    public int MaximumConcurrentPerUser { get; init; } = 3;
}
