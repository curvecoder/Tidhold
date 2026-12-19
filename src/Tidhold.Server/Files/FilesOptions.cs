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

    /// <summary>Longest name of a storage location.</summary>
    public int LocationNameMaximumLength { get; init; } = 64;
}
