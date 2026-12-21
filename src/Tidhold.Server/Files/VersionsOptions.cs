using Tidhold.Server.Settings;

namespace Tidhold.Server.Files;

/// <summary>Settings of the versions kept when a file is replaced (ADR 0028).</summary>
[AppliesAtOnce]
internal sealed class VersionsOptions
{
    public const string SectionName = "Tidhold:Versions";

    /// <summary>Whether replacing a file keeps its previous content; versions already kept stay until they expire.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Days a version is kept before the purge of the trash deletes it.</summary>
    public int RetentionDays { get; init; } = 30;

    /// <summary>Most versions kept for one file; the oldest goes when a new one is kept.</summary>
    public int MaximumPerFile { get; init; } = 10;
}
