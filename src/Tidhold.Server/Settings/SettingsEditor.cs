using System.Reflection;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Settings;

/// <summary>Reads and changes the settings shown in the administration (ADR 0024).</summary>
internal sealed partial class SettingsEditor(
    SettingsCatalog catalog,
    StoredSettings stored,
    SettingSecretProtector secrets,
    IConfiguration configuration,
    IServiceProvider services,
    TimeProvider clock,
    ILogger<SettingsEditor> logger)
{
    private const string FromDefault = "default";
    private const string FromConfiguration = "configuration";
    private const string FromAdministration = "administration";

    private static readonly MethodInfo CurrentOfMethod = typeof(SettingsEditor).GetMethod(nameof(CurrentOf), BindingFlags.Public | BindingFlags.Instance)
        ?? throw new InvalidOperationException($"{nameof(SettingsEditor)}.{nameof(CurrentOf)} is missing.");

    private static readonly MethodInfo ValidateMethod = typeof(SettingsEditor).GetMethod(nameof(Validate), BindingFlags.Public | BindingFlags.Instance)
        ?? throw new InvalidOperationException($"{nameof(SettingsEditor)}.{nameof(Validate)} is missing.");

    private static readonly MethodInfo ConfiguredOfMethod = typeof(SettingsEditor).GetMethod(nameof(ConfiguredOf), BindingFlags.Public | BindingFlags.Instance)
        ?? throw new InvalidOperationException($"{nameof(SettingsEditor)}.{nameof(ConfiguredOf)} is missing.");

    public IReadOnlyList<SettingView> List()
    {
        var current = new Dictionary<Type, object>();
        return [.. catalog.All.Select(setting => ViewOf(setting, current))];
    }

    /// <summary>The value in use, in the text form of the settings files.</summary>
    public string? ValueOf(SettingDescriptor setting)
    {
        var options = CurrentOfMethod.MakeGenericMethod(setting.OptionsType).Invoke(this, null)
            ?? throw new InvalidOperationException($"The settings {setting.OptionsType.Name} could not be read.");
        return SettingValueFormat.Format(setting.Property.GetValue(options));
    }

    /// <summary>Checks and stores a new value. Returns the reasons it was refused, empty when stored.</summary>
    public async Task<IReadOnlyList<string>> SetAsync(TidholdDbContext database, SettingDescriptor setting, string text, string by, CancellationToken cancellationToken)
    {
        if (!SettingValueFormat.TryParse(setting.Property.PropertyType, text, out var parsed))
        {
            return [$"The value is not a valid {KindOf(setting.Property.PropertyType)}."];
        }

        if (parsed is TimeSpan wait && wait > SettingsOptions.LongestWait && IsWait(setting.Property.Name))
        {
            var days = (int)SettingsOptions.LongestWait.TotalDays;
            return [$"This duration cannot be longer than {days} days."];
        }

        return await stored.ChangeAsync(() => CheckAndSaveAsync(database, setting, parsed, text, by, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<string>> CheckAndSaveAsync(TidholdDbContext database, SettingDescriptor setting, object? parsed, string text, string by, CancellationToken cancellationToken)
    {
        var failures = (IReadOnlyList<string>)(ValidateMethod.MakeGenericMethod(setting.OptionsType).Invoke(this, [setting, parsed]) ?? Array.Empty<string>());
        if (failures.Count > 0)
        {
            return failures;
        }

        var value = setting.IsSecret ? secrets.Protect(text) : SettingValueFormat.Format(parsed) ?? text;
        await stored.SaveAsync(database, setting.Key, value, by, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        LogChanged(setting.Key, by);
        return [];
    }

    /// <summary>
    /// Gives a setting back to the settings file or to its default. Returns the reasons it was refused, empty when done: the
    /// value of the file may not go with another value changed in the administration, and the server would not start again.
    /// </summary>
    public Task<IReadOnlyList<string>> ResetAsync(TidholdDbContext database, SettingDescriptor setting, string by, CancellationToken cancellationToken) =>
        stored.ChangeAsync(() => CheckAndResetAsync(database, setting, by, cancellationToken), cancellationToken);

    private async Task<IReadOnlyList<string>> CheckAndResetAsync(TidholdDbContext database, SettingDescriptor setting, string by, CancellationToken cancellationToken)
    {
        var configured = ConfiguredOfMethod.MakeGenericMethod(setting.OptionsType).Invoke(this, [setting]);
        var failures = (IReadOnlyList<string>)(ValidateMethod.MakeGenericMethod(setting.OptionsType).Invoke(this, [setting, configured]) ?? Array.Empty<string>());
        if (failures.Count > 0)
        {
            return failures;
        }

        await stored.RemoveAsync(database, setting.Key, cancellationToken).ConfigureAwait(false);
        LogReset(setting.Key, by);
        return [];
    }

    // What the server waits for itself, by a timer or a time limit.
    private static bool IsWait(string name) => name.EndsWith("Interval", StringComparison.Ordinal) || name.EndsWith("Timeout", StringComparison.Ordinal) || name.EndsWith("Wait", StringComparison.Ordinal);

    private static string KindOf(Type type) => type switch
    {
        _ when type == typeof(bool) => "boolean",
        _ when type == typeof(int) || type == typeof(long) || type == typeof(double) => "number",
        _ when type == typeof(TimeSpan) => "duration",
        _ when type.IsEnum => "choice",
        _ when SettingValueFormat.IsList(type) => "list",
        _ => "text",
    };

    private static string? LockReasonOf(FileOnlyReason? reason) => reason switch
    {
        null => null,
        FileOnlyReason.DataLocation => "data",
        FileOnlyReason.Access => "access",
        FileOnlyReason.Programs => "programs",
        FileOnlyReason.Destinations => "destinations",
        FileOnlyReason.SettingsScreen => "settings",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "A reason without a name in the API."),
    };

    private SettingView ViewOf(SettingDescriptor setting, Dictionary<Type, object> current)
    {
        if (!current.TryGetValue(setting.OptionsType, out var options))
        {
            options = CurrentOfMethod.MakeGenericMethod(setting.OptionsType).Invoke(this, null)
                ?? throw new InvalidOperationException($"The settings {setting.OptionsType.Name} could not be read.");
            current[setting.OptionsType] = options;
        }

        var value = SettingValueFormat.Format(setting.Property.GetValue(options));
        var type = setting.Property.PropertyType;
        return new SettingView(
            setting.Key,
            KindOf(type),
            setting.IsSecret ? null : value,
            setting.IsSecret ? null : setting.DefaultValue,
            SourceOf(setting, value),
            setting.IsLocked,
            setting.IsSensitive,
            LockReasonOf(setting.FileOnlyReason),
            setting.IsSecret,
            !string.IsNullOrEmpty(value),
            setting.AppliesAtOnce,
            !setting.AppliesAtOnce && stored.ChangedSinceStart(setting.Key),
            type.IsEnum ? Enum.GetNames(type) : []);
    }

    private string SourceOf(SettingDescriptor setting, string? value)
    {
        if (!setting.IsLocked && stored.IsStored(setting.Key))
        {
            return FromAdministration;
        }

        // The shipped settings file repeats every default, so a value equal to the default is shown as the default.
        return configuration.GetSection(setting.Key).Exists() && !string.Equals(value, setting.DefaultValue, StringComparison.Ordinal)
            ? FromConfiguration
            : FromDefault;
    }

    /// <summary>Settings in use, read through the monitor so that a change made here shows at once.</summary>
    public TOptions CurrentOf<TOptions>()
        where TOptions : class => services.GetRequiredService<IOptionsMonitor<TOptions>>().CurrentValue;

    /// <summary>The value the setting has without the administration: the one of the settings file, or its default.</summary>
    public object? ConfiguredOf<TOptions>(SettingDescriptor setting)
        where TOptions : class, new()
    {
        var section = setting.Key[..setting.Key.LastIndexOf(':')];
        return setting.Property.GetValue(configuration.GetSection(section).Get<TOptions>() ?? new TOptions());
    }

    /// <summary>Runs the start checks of the settings class on a copy that holds the new value.</summary>
    public List<string> Validate<TOptions>(SettingDescriptor setting, object? value)
        where TOptions : class
    {
        var candidate = services.GetRequiredService<IOptionsFactory<TOptions>>().Create(Options.DefaultName);
        setting.Property.SetValue(candidate, value);
        return [.. services.GetServices<IValidateOptions<TOptions>>()
            .Select(validator => validator.Validate(Options.DefaultName, candidate))
            .Where(result => result.Failed)
            .SelectMany(result => result.Failures ?? [])
            .Concat(services.GetServices<IDependentSettingsCheck<TOptions>>().Select(check => check.FailureOf(candidate)).OfType<string>())];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Setting {Key} changed in the administration by {By}")]
    private partial void LogChanged(string key, string by);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Setting {Key} returned to the configuration by {By}")]
    private partial void LogReset(string key, string by);
}
