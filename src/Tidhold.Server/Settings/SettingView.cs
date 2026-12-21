namespace Tidhold.Server.Settings;

/// <summary>A setting as the administration shows it. A secret never carries its value.</summary>
/// <param name="Key">Full key, such as <c>Tidhold:RateLimiting:PermitLimit</c>.</param>
/// <param name="Kind">How the value is edited: text, number, boolean, duration, list or choice.</param>
/// <param name="Value">Value in use, null for a secret.</param>
/// <param name="DefaultValue">Value built into the server, null for a secret.</param>
/// <param name="Source">Where the value in use comes from: default, configuration or administration.</param>
/// <param name="Locked">True when only the configuration file may change it.</param>
/// <param name="Sensitive">True when a change needs the password and second factor typed again (ADR 0037).</param>
/// <param name="LockReason">For a locked setting, why: data, access, programs, destinations or settings. Null otherwise.</param>
/// <param name="IsSecret">True for passwords and tokens: they are written, never read back.</param>
/// <param name="IsSet">For a secret, whether a value is in use.</param>
/// <param name="AppliesAtOnce">True when a change applies without a restart.</param>
/// <param name="WaitsForRestart">True when a change made since the start applies only after a restart.</param>
/// <param name="Choices">Allowed values of a choice.</param>
internal sealed record SettingView(
    string Key,
    string Kind,
    string? Value,
    string? DefaultValue,
    string Source,
    bool Locked,
    bool Sensitive,
    string? LockReason,
    bool IsSecret,
    bool IsSet,
    bool AppliesAtOnce,
    bool WaitsForRestart,
    IReadOnlyList<string> Choices);

/// <summary>New value of a setting, in the text form of the settings files. A list holds one entry per line.</summary>
internal sealed record SettingChange(string? Value);
