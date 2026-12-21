namespace Tidhold.Server.Settings;

/// <summary>How settings changed in the administration are used (section <c>Tidhold:Settings</c>, ADR 0024).</summary>
internal sealed class SettingsOptions
{
    public const string SectionName = "Tidhold:Settings";

    /// <summary>
    /// True ignores every value changed in the administration, for a server that no longer starts after a change.
    /// They stay in the database and apply again once this is false.
    /// </summary>
    public bool IgnoreStored { get; init; }

    /// <summary>Exit code of a restart asked from the administration. On any code but 0, systemd starts the service again.</summary>
    public int RestartExitCode { get; init; } = 75;
}
