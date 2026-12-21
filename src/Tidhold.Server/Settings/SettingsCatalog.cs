using System.Collections.Frozen;
using System.Reflection;

namespace Tidhold.Server.Settings;

/// <summary>
/// Every setting the server declares, found on the settings classes that carry a <c>SectionName</c>, the same rule the
/// configuration reference test follows (ADR 0024).
/// </summary>
internal sealed class SettingsCatalog
{
    private const string SectionNameField = "SectionName";

    /// <summary>
    /// Sections only the configuration file may set. A taken-over administrator session must not be able to widen who
    /// reaches the server, where data lives and how it is protected, keep its own session alive after it is revoked,
    /// switch off the sign-in and block-list protections, hand more file types to the document converters, or send the
    /// notification credentials to a server of its choosing.
    /// </summary>
    private static readonly FrozenSet<string> LockedSections = new[]
    {
        "Tidhold:Storage", "Tidhold:Database", "Tidhold:DataProtection", "Tidhold:ReverseProxy", "Tidhold:Administration",
        "Tidhold:SecurityHeaders", "Tidhold:Hsts", "Tidhold:Interface", "Tidhold:ApiDocument", "Tidhold:Security",
        "Tidhold:Passkeys", "Tidhold:Accounts", "Tidhold:SignInProtection", "Tidhold:BlockList", "Tidhold:Previews",
        "Tidhold:Thumbnails", "Tidhold:MediaTypes", "Tidhold:Notifications:Ntfy", "Tidhold:Notifications:Email", SettingsOptions.SectionName,
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Single settings that would exempt the API from the request limit, let one IPv6 client spread over many
    /// partitions, weaken public link passwords and their lockout, break every public link response, or send the users'
    /// digests, with their folder names, to a server of its choosing.
    /// </summary>
    private static readonly FrozenSet<string> LockedKeys = new[]
    {
        "Tidhold:RateLimiting:ExemptPaths", "Tidhold:RateLimiting:Ipv6PrefixLength", "Tidhold:PublicLinks:PasswordMinimumLength",
        "Tidhold:PublicLinks:PasswordMaximumLength", "Tidhold:PublicLinks:UnlockMaxFailures", "Tidhold:PublicLinks:UnlockLockoutDuration",
        "Tidhold:PublicLinks:UnlockLifetime", "Tidhold:PublicLinks:RobotsTag", "Tidhold:Files:DefaultLocationFolder",
        "Tidhold:Activity:NtfyServer",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Paths, folders, files and commands: the server would read, write or run what they name.</summary>
    private static readonly string[] LockedSuffixes = ["Path", "Directory", "Command", "File"];

    private static readonly string[] SecretSuffixes = ["Password", "AccessToken"];

    private readonly FrozenDictionary<string, SettingDescriptor> _settings = Discover(typeof(SettingsCatalog).Assembly)
        .ToFrozenDictionary(setting => setting.Key, StringComparer.OrdinalIgnoreCase);

    public IEnumerable<SettingDescriptor> All => _settings.Values.OrderBy(setting => setting.Key, StringComparer.Ordinal);

    public SettingDescriptor? Find(string key) => _settings.GetValueOrDefault(key);

    public IEnumerable<SettingDescriptor> Of(Type optionsType) => _settings.Values.Where(setting => setting.OptionsType == optionsType);

    private static IEnumerable<SettingDescriptor> Discover(Assembly assembly)
    {
        foreach (var type in assembly.GetTypes())
        {
            if (type.GetField(SectionNameField, BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue() is not string section)
            {
                continue;
            }

            var defaults = DefaultsOf(type);
            var appliesAtOnce = type.GetCustomAttribute<AppliesAtOnceAttribute>() is not null;
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.CanWrite && SettingValueFormat.IsSupported(property.PropertyType)))
            {
                var key = $"{section}:{property.Name}";
                yield return new SettingDescriptor(
                    key,
                    type,
                    property,
                    defaults is null ? null : SettingValueFormat.Format(property.GetValue(defaults)),
                    property.PropertyType == typeof(string) && SecretSuffixes.Any(suffix => property.Name.EndsWith(suffix, StringComparison.Ordinal)),
                    IsLocked(section, key, property.Name),
                    appliesAtOnce && property.GetCustomAttribute<ReadAtStartAttribute>() is null);
            }
        }
    }

    private static bool IsLocked(string section, string key, string name) =>
        LockedSections.Contains(section) || LockedKeys.Contains(key) || LockedSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal));

    private static object? DefaultsOf(Type type)
    {
        try
        {
            return Activator.CreateInstance(type, nonPublic: true);
        }
        catch (MissingMethodException)
        {
            // A settings class without a constructor taking nothing has no defaults to show. Its values still come from the files.
            return null;
        }
    }
}
