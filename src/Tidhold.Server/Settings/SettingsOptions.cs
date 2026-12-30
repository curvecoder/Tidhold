namespace Tidhold.Server.Settings;

/// <summary>How settings changed in the administration are used (section <c>Tidhold:Settings</c>, ADR 0024).</summary>
internal sealed class SettingsOptions
{
    /// <summary>Longest time the system can wait at once, a little under 2^31 milliseconds. A longer one stops the server when it starts.</summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromDays(24);

    public const string SectionName = "Tidhold:Settings";

    /// <summary>
    /// True ignores every value changed in the administration, for a server that no longer starts after a change.
    /// They stay in the database and apply again once this is false.
    /// </summary>
    public bool IgnoreStored { get; init; }

    /// <summary>Exit code of a restart asked from the administration. On any code but 0, systemd starts the service again.</summary>
    public int RestartExitCode { get; init; } = 75;

    /// <summary>
    /// Time during which an administrator who typed their password and second factor again may change sensitive settings
    /// without typing them once more (ADR 0037), and any user their second factors (ADR 0077).
    /// </summary>
    public TimeSpan ReauthenticationLifetime { get; init; } = TimeSpan.FromMinutes(5);
}
