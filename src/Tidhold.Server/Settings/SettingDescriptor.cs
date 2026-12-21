using System.Reflection;

namespace Tidhold.Server.Settings;

/// <summary>One setting the server declares: a property of a settings class with a <c>SectionName</c>.</summary>
internal sealed record SettingDescriptor(
    string Key,
    Type OptionsType,
    PropertyInfo Property,
    string? DefaultValue,
    bool IsSecret,
    SettingLevel Level,
    FileOnlyReason? FileOnlyReason,
    bool AppliesAtOnce)
{
    public string Section => Key[..Key.LastIndexOf(':')];

    /// <summary>True when only the settings file may change it.</summary>
    public bool IsLocked => Level == SettingLevel.FileOnly;

    /// <summary>True when a change from the administration needs the password and second factor again.</summary>
    public bool IsSensitive => Level == SettingLevel.Sensitive;
}
