using System.Reflection;

namespace Tidhold.Server.Settings;

/// <summary>One setting the server declares: a property of a settings class with a <c>SectionName</c>.</summary>
internal sealed record SettingDescriptor(
    string Key,
    Type OptionsType,
    PropertyInfo Property,
    string? DefaultValue,
    bool IsSecret,
    bool IsLocked,
    bool AppliesAtOnce)
{
    public string Section => Key[..Key.LastIndexOf(':')];
}
