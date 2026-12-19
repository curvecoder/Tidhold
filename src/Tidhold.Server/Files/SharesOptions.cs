namespace Tidhold.Server.Files;

/// <summary>Limits of the directory users search to find people and groups to share with (ADR 0009).</summary>
internal sealed class SharesOptions
{
    public const string SectionName = "Tidhold:Shares";

    /// <summary>Fewest characters a directory search needs, so that one request cannot list every account.</summary>
    public int DirectoryQueryMinimumLength { get; init; } = 2;

    /// <summary>Most users, and most groups, one directory search returns.</summary>
    public int DirectoryMaximumResults { get; init; } = 20;

    /// <summary>Longest text a directory search accepts.</summary>
    public int DirectoryQueryMaximumLength { get; init; } = 64;

    /// <summary>Directory searches one user may run per <see cref="DirectorySearchWindow"/>; more are refused with 429.</summary>
    public int DirectorySearchLimit { get; init; } = 30;

    /// <summary>Window over which <see cref="DirectorySearchLimit"/> is counted.</summary>
    public TimeSpan DirectorySearchWindow { get; init; } = TimeSpan.FromMinutes(1);
}
