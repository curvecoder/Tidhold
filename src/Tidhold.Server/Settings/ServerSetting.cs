namespace Tidhold.Server.Settings;

/// <summary>A setting changed in the administration. It overrides the configuration files (ADR 0024).</summary>
internal sealed class ServerSetting
{
    /// <summary>Full key, such as <c>Tidhold:RateLimiting:PermitLimit</c>.</summary>
    public required string Key { get; init; }

    /// <summary>Value as the setting's text form. Secrets are kept encrypted with a <c>dp1:</c> prefix.</summary>
    public required string Value { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string UpdatedBy { get; set; } = string.Empty;
}
