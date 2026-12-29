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
    /// Sections whose every setting stays in the settings file, a setting added to them later included: each one decides where
    /// data lives, who reaches the server or how this screen works (ADR 0037).
    /// </summary>
    private static readonly FrozenDictionary<string, FileOnlyReason> FileOnlySections = new Dictionary<string, FileOnlyReason>(StringComparer.Ordinal)
    {
        ["Tidhold:Storage"] = FileOnlyReason.DataLocation,
        ["Tidhold:Database"] = FileOnlyReason.DataLocation,
        ["Tidhold:DataProtection"] = FileOnlyReason.DataLocation,
        ["Tidhold:ReverseProxy"] = FileOnlyReason.Access,
        ["Tidhold:Administration"] = FileOnlyReason.Access,
        ["Tidhold:SecurityHeaders"] = FileOnlyReason.Access,
        ["Tidhold:Hsts"] = FileOnlyReason.Access,
        ["Tidhold:Interface"] = FileOnlyReason.Access,
        ["Tidhold:ApiDocument"] = FileOnlyReason.Access,
        ["Tidhold:MediaTypes"] = FileOnlyReason.Programs,
        ["Tidhold:Notifications:Ntfy"] = FileOnlyReason.Destinations,
        ["Tidhold:Notifications:Email"] = FileOnlyReason.Destinations,
        ["Tidhold:Notifications:Webhook"] = FileOnlyReason.Destinations,
        [SettingsOptions.SectionName] = FileOnlyReason.SettingsScreen,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Single settings that stay in the settings file. A taken-over administrator session must not be able to change how
    /// browsers protect the session cookie, move the passkeys to another domain, exempt paths from the request limit, let one
    /// IPv6 client spread over many partitions, let search engines list the link pages, hand more file types to the
    /// converters, or send the users' digests to a server of its choosing.
    /// </summary>
    private static readonly FrozenDictionary<string, FileOnlyReason> FileOnlyKeys = new Dictionary<string, FileOnlyReason>(StringComparer.Ordinal)
    {
        ["Tidhold:Accounts:CookieNamePrefix"] = FileOnlyReason.Access,
        ["Tidhold:Passkeys:ServerDomain"] = FileOnlyReason.Access,
        ["Tidhold:RateLimiting:ExemptPaths"] = FileOnlyReason.Access,
        ["Tidhold:RateLimiting:Ipv6PrefixLength"] = FileOnlyReason.Access,
        ["Tidhold:PublicLinks:RobotsTag"] = FileOnlyReason.Access,
        ["Tidhold:Emergency:MaximumRecoveryLinkLifetime"] = FileOnlyReason.Access,
        ["Tidhold:Files:DefaultLocationFolder"] = FileOnlyReason.DataLocation,
        ["Tidhold:Thumbnails:Loaders"] = FileOnlyReason.Programs,
        ["Tidhold:Thumbnails:Extensions"] = FileOnlyReason.Programs,
        ["Tidhold:Previews:ConvertedExtensions"] = FileOnlyReason.Programs,
        ["Tidhold:Previews:PdfExtensions"] = FileOnlyReason.Programs,
        ["Tidhold:Activity:NtfyServer"] = FileOnlyReason.Destinations,
        ["Tidhold:Push:Subject"] = FileOnlyReason.Destinations,
        ["Tidhold:Push:AllowedServiceHosts"] = FileOnlyReason.Destinations,
        ["Tidhold:Push:Proxy"] = FileOnlyReason.Destinations,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Text settings whose name ends so hold a path the server reads, writes or runs. Only text settings: a number such as
    /// <c>Versions:MaximumPerFile</c> names no file.
    /// </summary>
    private static readonly (string Suffix, FileOnlyReason Reason)[] FileOnlySuffixes =
    [
        ("Path", FileOnlyReason.Programs), ("Command", FileOnlyReason.Programs), ("Directory", FileOnlyReason.DataLocation), ("File", FileOnlyReason.DataLocation),
    ];

    /// <summary>
    /// Settings that weaken a protection when they are raised or lowered: sign-in and link lockouts, password lengths, the cost of
    /// password hashes, the bound on their computations and the refusal of leaked passwords, session
    /// and link lifetimes, request limits, the block list and the automatic bans, the size of the allowed networks lists, the
    /// security log, the limits that bound a hostile file in the
    /// thumbnail and conversion processes, the directory search and the chat directory that could list every account, and the
    /// alerts. Also the settings that decide how long users' trash, versions, messages, activity and expired links are kept: shortening them
    /// deletes that data at the next purge. A stolen session alone cannot change them (ADR 0037).
    /// </summary>
    private static readonly FrozenSet<string> SensitiveKeys = new[]
    {
        "Tidhold:Accounts:PasswordMinimumLength", "Tidhold:Accounts:PasswordMaximumLength", "Tidhold:Accounts:RequestBodyLimit",
        "Tidhold:Accounts:SessionLifetime", "Tidhold:Accounts:SessionValidationInterval", "Tidhold:Accounts:RecoveryCodeCount",
        "Tidhold:Accounts:SecondFactorTimeout", "Tidhold:Accounts:InvitationLifetime", "Tidhold:Accounts:ResetLinkLifetime",
        "Tidhold:Activity:EmailConfirmationLifetime", "Tidhold:Activity:EmailConfirmationMaximumAttempts", "Tidhold:Activity:NtfyTopicMinimumLength",
        "Tidhold:ApiTokens:MaximumPerAccount", "Tidhold:ApiTokens:MaximumLifetimeDays", "Tidhold:ApiTokens:MaximumNetworks",
        "Tidhold:Activity:RetentionDays", "Tidhold:Chat:RetentionDays", "Tidhold:Trash:RetentionDays",
        "Tidhold:ProtectedFolders:UnlockDuration", "Tidhold:ProtectedFolders:MaximumPerAccount",
        "Tidhold:Versions:Enabled", "Tidhold:Versions:MaximumPerFile", "Tidhold:Versions:RetentionDays",
        "Tidhold:BlockList:MaximumEntries", "Tidhold:BlockList:MaximumDuration", "Tidhold:AllowedNetworks:MaximumEntries",
        "Tidhold:AutoBan:Enabled", "Tidhold:AutoBan:LockoutsBeforeBan", "Tidhold:AutoBan:Window", "Tidhold:AutoBan:Duration",
        "Tidhold:AutoBan:TrackedAddresses", "Tidhold:AutoBan:QueueCapacity", "Tidhold:AutoBan:MaximumEntries",
        "Tidhold:Calendars:MaximumObjectBytes", "Tidhold:Calendars:MaximumRequestBytes", "Tidhold:Calendars:MaximumMultigetHrefs",
        "Tidhold:Calendars:MaximumSyncResults", "Tidhold:Calendars:MaximumImportBytes", "Tidhold:Calendars:MaximumImportObjects",
        "Tidhold:Calendars:MaximumImportTextBytes",
        "Tidhold:Chat:RequestBodyLimit", "Tidhold:Chat:Directory",
        "Tidhold:Passwords:HashMemoryMegabytes", "Tidhold:Passwords:HashIterations", "Tidhold:Passwords:MaximumConcurrentHashes",
        "Tidhold:Passwords:MaximumHashWait", "Tidhold:Passwords:LegacyHashCheckInterval", "Tidhold:Passwords:RefuseLeakedPasswords",
        "Tidhold:Notifications:CheckInterval", "Tidhold:Notifications:RepeatInterval", "Tidhold:Notifications:ErrorThreshold", "Tidhold:Notifications:ErrorWindow",
        "Tidhold:Notifications:BackupMaximumAge",
        "Tidhold:Previews:ConversionTimeout", "Tidhold:Previews:MaximumConcurrentConversions", "Tidhold:Previews:MaximumWaiting",
        "Tidhold:Previews:SourceMaximumBytes", "Tidhold:Previews:OutputMaximumBytes", "Tidhold:Previews:CacheMaximumBytes",
        "Tidhold:PublicLinks:PasswordMinimumLength", "Tidhold:PublicLinks:PasswordMaximumLength", "Tidhold:PublicLinks:UnlockMaxFailures",
        "Tidhold:PublicLinks:UnlockLockoutDuration", "Tidhold:PublicLinks:UnlockLifetime", "Tidhold:PublicLinks:TrackedLinks",
        "Tidhold:PublicLinks:UnlockFormMaximumBytes", "Tidhold:PublicLinks:MaximumLifetime", "Tidhold:PublicLinks:ExpiredLinkRetention",
        "Tidhold:RateLimiting:PermitLimit", "Tidhold:RateLimiting:SyncPermitLimit", "Tidhold:RateLimiting:Window",
        "Tidhold:Security:EventInterval", "Tidhold:Security:MaximumPathLength", "Tidhold:Security:QueueCapacity", "Tidhold:Security:TrackedClients",
        "Tidhold:Shares:DirectoryQueryMinimumLength", "Tidhold:Shares:DirectorySearchLimit", "Tidhold:Shares:DirectorySearchWindow", "Tidhold:Shares:DirectoryMaximumResults",
        "Tidhold:SignInProtection:AccountMaxFailures", "Tidhold:SignInProtection:AccountLockoutDuration", "Tidhold:SignInProtection:AddressMaxFailures",
        "Tidhold:SignInProtection:AddressLockoutDuration", "Tidhold:SignInProtection:MaximumLockoutDuration", "Tidhold:SignInProtection:TrackedAddresses",
        "Tidhold:Thumbnails:SourceMaximumBytes", "Tidhold:Thumbnails:MaximumPixels", "Tidhold:Thumbnails:MaximumConcurrent", "Tidhold:Thumbnails:MaximumWaiting",
        "Tidhold:Thumbnails:Timeout", "Tidhold:Thumbnails:OutputMaximumBytes", "Tidhold:Thumbnails:LibvipsThreads", "Tidhold:Thumbnails:CacheMaximumBytes",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly string[] SecretSuffixes = ["Password", "AccessToken", "Secret"];

    /// <summary>
    /// The sections the level lists name. A misspelled name matches no section and leaves its settings at the plain level
    /// without any error, so a test checks that each one is the section of an options class.
    /// </summary>
    internal static IEnumerable<string> SectionsNamedInLevels => FileOnlySections.Keys;

    /// <summary>The keys the level lists name, which a test finds in the catalog for the same reason.</summary>
    internal static IEnumerable<string> KeysNamedInLevels => FileOnlyKeys.Keys.Concat(SensitiveKeys);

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
                var reason = FileOnlyReasonOf(section, key, property);
                yield return new SettingDescriptor(
                    key,
                    type,
                    property,
                    defaults is null ? null : SettingValueFormat.Format(property.GetValue(defaults)),
                    IsSecretProperty(property),
                    reason is null ? LevelOf(key) : SettingLevel.FileOnly,
                    reason,
                    appliesAtOnce && property.GetCustomAttribute<ReadAtStartAttribute>() is null);
            }
        }
    }

    private static FileOnlyReason? FileOnlyReasonOf(string section, string key, PropertyInfo property)
    {
        if (FileOnlySections.TryGetValue(section, out var sectionReason))
        {
            return sectionReason;
        }

        if (FileOnlyKeys.TryGetValue(key, out var keyReason))
        {
            return keyReason;
        }

        // Secrets go with the address they are sent to, which the settings file alone decides.
        if (IsSecretProperty(property))
        {
            return FileOnlyReason.Destinations;
        }

        return property.PropertyType == typeof(string)
            ? FileOnlySuffixes.Where(entry => property.Name.EndsWith(entry.Suffix, StringComparison.Ordinal)).Select(entry => (FileOnlyReason?)entry.Reason).FirstOrDefault()
            : null;
    }

    private static SettingLevel LevelOf(string key) => SensitiveKeys.Contains(key) ? SettingLevel.Sensitive : SettingLevel.Plain;

    private static bool IsSecretProperty(PropertyInfo property) =>
        property.PropertyType == typeof(string) && SecretSuffixes.Any(suffix => property.Name.EndsWith(suffix, StringComparison.Ordinal));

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
