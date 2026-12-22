namespace Tidhold.Ctl;

/// <summary>
/// Settings of tidholdctl (ADR 0012), read from tidholdctl.json beside it, then from the file named by the
/// TIDHOLDCTL_SETTINGS environment variable, then from environment variables.
/// </summary>
internal sealed class ReleasesOptions
{
    public const string SectionName = "Tidhold:Releases";

    /// <summary>Folder holding releases/, current-release and previous-release.</summary>
    public string InstallDirectory { get; init; } = "/opt/tidhold";

    /// <summary>
    /// Address of the server for the health and smoke checks when <see cref="ServerSettingsFile"/> names no Urls.
    /// </summary>
    public string ServerAddress { get; init; } = "http://127.0.0.1:5000";

    /// <summary>The server's own settings file, whose Urls tells where the server listens.</summary>
    public string ServerSettingsFile { get; init; } = "/etc/tidhold/tidhold.json";

    /// <summary>Command, then its arguments, that restarts the server.</summary>
    public string[] RestartCommand { get; set; } = [];

    /// <summary>Command, then its arguments, that stops the server.</summary>
    public string[] StopCommand { get; set; } = [];

    /// <summary>Command, then its arguments, that starts the server.</summary>
    public string[] StartCommand { get; set; } = [];

    /// <summary>Longest time a service command may take.</summary>
    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Longest time the server may take to answer /health/ready after a restart.</summary>
    public TimeSpan ReadyTimeout { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Time between two calls of /health/ready while waiting.</summary>
    public TimeSpan ReadyPollInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Longest time one check request may take.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Largest archive update accepts, in bytes. Release archives are about 100 MB.</summary>
    public long MaximumArchiveSize { get; init; } = 1L << 30;

    /// <summary>Releases kept by prune, besides the current and the previous one.</summary>
    public int ReleasesToKeep { get; init; } = 3;

    /// <summary>The server's database file, put back by rollback --restore-database.</summary>
    public string DatabaseFile { get; init; } = "/var/lib/tidhold/tidhold.db";

    /// <summary>Public key that must have signed SHA256SUMS.txt before an update installs anything (ADR 0017).</summary>
    public string SigningKeyFile { get; init; } = "/etc/tidhold/release-signing.pub";

    /// <summary>Folder where the server writes a database backup before each migration.</summary>
    public string BackupDirectory { get; init; } = "/var/lib/tidhold/backups";

    /// <summary>
    /// File that allowed-networks clear writes, which the server reads at its start to empty the allowed networks lists
    /// (ADR 0039). It must match the server's data folder and Tidhold:AllowedNetworks:ClearRequestFile.
    /// </summary>
    public string AllowedNetworksClearFile { get; init; } = "/var/lib/tidhold/clear-allowed-networks";

    /// <summary>
    /// File that lockdown writes, which the server reads at its start to start or lift the lockdown (ADR 0040). It must match
    /// the server's data folder and Tidhold:Emergency:LockdownRequestFile.
    /// </summary>
    public string LockdownRequestFile { get; init; } = "/var/lib/tidhold/lockdown";

    /// <summary>
    /// File that recover-admin writes, which the server reads at its start to issue the recovery link (ADR 0040). It must
    /// match the server's data folder and Tidhold:Emergency:AdministratorRecoveryRequestFile.
    /// </summary>
    public string AdministratorRecoveryRequestFile { get; init; } = "/var/lib/tidhold/recover-administrator";

    /// <summary>
    /// Bound of <see cref="RecoveryLinkLifetime"/>, the default of the server's <c>Tidhold:Emergency:MaximumRecoveryLinkLifetime</c>:
    /// a longer link would be refused at the server's start, after the restart.
    /// </summary>
    public static readonly TimeSpan MaximumRecoveryLinkLifetime = TimeSpan.FromDays(1);

    /// <summary>Time the link of recover-admin works, counted from when tidholdctl writes the request.</summary>
    public TimeSpan RecoveryLinkLifetime { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Address people open Tidhold with, such as https://cloud.example.org, put before the link recover-admin prints. Empty
    /// prints the link without it. The server itself does not know this address (ADR 0010).
    /// </summary>
    public string PublicAddress { get; init; } = string.Empty;
}
