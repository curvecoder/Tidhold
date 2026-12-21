namespace Tidhold.Server.Data;

/// <summary>Where the database lives and how many copies are kept before updates change its schema.</summary>
internal sealed class DatabaseOptions
{
    public const string SectionName = "Tidhold:Database";

    /// <summary>File name of the database inside the data directory.</summary>
    public string FileName { get; init; } = "tidhold.db";

    /// <summary>Folder of the copies made before a migration. Empty means <c>backups</c> inside the data directory.</summary>
    public string BackupDirectory { get; init; } = string.Empty;

    /// <summary>Number of copies kept. Older ones are deleted after each new copy.</summary>
    public int BackupsToKeep { get; init; } = 10;
}
