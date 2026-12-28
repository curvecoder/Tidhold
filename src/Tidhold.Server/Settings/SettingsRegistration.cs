using System.Reflection;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Settings;

/// <summary>Settings changed in the administration: storage, application to the settings classes, restart (ADR 0024).</summary>
internal static class SettingsRegistration
{
    public static IServiceCollection AddTidholdSettings(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SettingsOptions>()
            .Bind(configuration.GetSection(SettingsOptions.SectionName))
            .Validate(options => options.RestartExitCode is > 0 and < 256, $"The setting {SettingsOptions.SectionName}:RestartExitCode must be between 1 and 255, since systemd starts the service again only on a code other than 0.")
            .Validate(options => options.ReauthenticationLifetime > TimeSpan.Zero, $"The setting {SettingsOptions.SectionName}:ReauthenticationLifetime must be greater than zero.")
            .ValidateOnStart();

        var catalog = new SettingsCatalog();
        services.AddSingleton(catalog);
        services.AddSingleton<StoredSettings>();
        services.AddSingleton<SettingSecretProtector>();
        services.AddSingleton<IServerRestart, ServerRestart>();
        services.AddScoped<SettingsEditor>();
        services.AddScoped<SettingChangeReporter>();
        services.AddSingleton<SensitiveChangeCheck>();
        services.AddSingleton(typeof(IPostConfigureOptions<>), typeof(StoredSettingsApplier<>));
        services.AddHostedService<StoredSettingsNotice>();
        foreach (var type in catalog.All.Select(setting => setting.OptionsType).Distinct())
        {
            // Only the server's own classes: a change source on the logging settings would make logging depend on the database.
            services.AddSingleton(typeof(IOptionsChangeTokenSource<>).MakeGenericType(type), typeof(StoredSettingsChangeSource<>).MakeGenericType(type));

            if (type.GetProperties().Any(property => property.GetCustomAttribute<WaitedForAttribute>() is not null))
            {
                services.AddSingleton(typeof(IValidateOptions<>).MakeGenericType(type), typeof(LongestWaitCheck<>).MakeGenericType(type));
            }

            // Consumers of these classes read Value at each use. Following the monitor lets a change apply at once.
            if (type.GetCustomAttribute<AppliesAtOnceAttribute>() is not null)
            {
                services.AddSingleton(typeof(IOptions<>).MakeGenericType(type), typeof(LiveOptions<>).MakeGenericType(type));
            }
        }

        return services;
    }
}
