using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Tidhold.Server.Settings;

/// <summary>Puts the values changed in the administration on a settings class, after the files and before validation.</summary>
internal sealed class StoredSettingsApplier<TOptions>(SettingsCatalog catalog, IServiceProvider services) : IPostConfigureOptions<TOptions>
    where TOptions : class
{
    public void PostConfigure(string? name, TOptions options)
    {
        var editable = catalog.Of(typeof(TOptions)).Where(setting => !setting.IsLocked).ToList();
        if (editable.Count == 0)
        {
            return;
        }

        // Asked for only here: this runs for every settings class of the host, logging included, which the stored values depend on.
        var stored = services.GetRequiredService<StoredSettings>();
        if (stored.IgnoresStored)
        {
            return;
        }

        foreach (var setting in editable)
        {
            if (!stored.TryGet(setting.Key, out var text))
            {
                continue;
            }

            // The protector is asked for only when a secret is stored: Data Protection reads settings of its own.
            var value = setting.IsSecret ? services.GetRequiredService<SettingSecretProtector>().Unprotect(text) : text;
            if (SettingValueFormat.TryParse(setting.Property.PropertyType, value, out var parsed))
            {
                setting.Property.SetValue(options, parsed);
            }
        }
    }
}

/// <summary>Tells the settings monitors that a value changed in the administration.</summary>
internal sealed class StoredSettingsChangeSource<TOptions>(StoredSettings stored) : IOptionsChangeTokenSource<TOptions>
{
    public string? Name => Options.DefaultName;

    public IChangeToken GetChangeToken() => stored.Watch();
}

/// <summary>
/// <see cref="IOptions{TOptions}"/> that follows the monitor, for the classes marked <see cref="AppliesAtOnceAttribute"/>:
/// their consumers read <c>Value</c> at each use and see a change without a restart.
/// </summary>
internal sealed class LiveOptions<TOptions>(IOptionsMonitor<TOptions> monitor) : IOptions<TOptions>
    where TOptions : class
{
    public TOptions Value => monitor.CurrentValue;
}
