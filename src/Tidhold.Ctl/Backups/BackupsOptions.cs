namespace Tidhold.Ctl.Backups;

/// <summary>
/// Settings of the scheduled backups of tidholdctl (ADR 0050), read from the same files as <see cref="ReleasesOptions"/>.
/// The database file and the data folder come from <see cref="ReleasesOptions.DatabaseFile"/>.
/// </summary>
internal sealed class BackupsOptions
{
    public const string SectionName = "Tidhold:Backups";

    /// <summary>Folder, typically on another disk, that holds the copies. Empty turns backups off.</summary>
    public string Destination { get; init; } = string.Empty;

    /// <summary>Copies kept. The oldest is removed once a new copy has passed its check.</summary>
    public int CopiesToKeep { get; init; } = 7;

    /// <summary>Files of each new copy whose content is compared with the source by their SHA-256 hash.</summary>
    public int CheckSampleSize { get; init; } = 20;

    /// <summary>When the timer runs the backup, as a systemd calendar expression. Applied by <c>backup --enable</c>.</summary>
    public string Schedule { get; init; } = "*-*-* 03:30:00";

    /// <summary>The server's Data Protection keys folder, the default of <c>Tidhold:DataProtection:KeysDirectory</c>.</summary>
    public string KeysDirectory { get; init; } = "/var/lib/tidhold/keys";

    /// <summary>
    /// Folders or files of settings copied with the data, so that a server can be set up again. Restore leaves them alone.
    /// Like the commands of <see cref="ReleasesOptions"/>, the list is set in tidholdctl.json: a list given in the class
    /// would be extended, not replaced, by the one of the file.
    /// </summary>
    public string[] SettingsPaths { get; set; } = [];

    /// <summary>
    /// Command, then its arguments, that runs a program as the service account. tidholdctl puts its own path and arguments
    /// after it when root asks for a backup or a restore, so that root never writes in the folders of the service account.
    /// </summary>
    public string[] ServiceAccountCommand { get; set; } = [];

    /// <summary>Folder of the systemd units, where <c>backup --enable</c> writes the schedule and the destination.</summary>
    public string SystemdDirectory { get; init; } = "/etc/systemd/system";

    /// <summary>The service manager's program, which <c>backup --enable</c> and <c>--disable</c> run.</summary>
    public string SystemctlPath { get; init; } = "/usr/bin/systemctl";
}
