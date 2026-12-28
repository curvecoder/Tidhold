using System.Reflection;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Settings;

/// <summary>
/// Refuses at the start a duration no timer can wait for. The server would otherwise start, stop when the timer is made, and
/// start again without end. <c>60</c> in a settings file means 60 days.
/// </summary>
internal sealed class LongestWaitCheck<TOptions>(SettingsCatalog catalog) : IValidateOptions<TOptions>
    where TOptions : class
{
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
        var tooLong = catalog.All
            .Where(setting => setting.OptionsType == typeof(TOptions) && setting.Property.GetCustomAttribute<WaitedForAttribute>() is not null)
            .Where(setting => setting.Property.GetValue(options) is TimeSpan wait && wait > SettingsOptions.LongestWait)
            .Select(setting => $"The setting {setting.Key} cannot be longer than {(int)SettingsOptions.LongestWait.TotalDays} days. Write 00:01:00 for one minute.")
            .ToList();
        return tooLong.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(tooLong);
    }
}
