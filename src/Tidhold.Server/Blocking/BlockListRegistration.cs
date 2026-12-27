using Microsoft.Extensions.Options;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Blocking;

/// <summary>Settings, services and middleware of the block list and of the automatic bans.</summary>
internal static class BlockListRegistration
{
    public static IServiceCollection AddTidholdBlockList(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = BlockListOptions.SectionName;
        services.AddOptions<BlockListOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumEntries >= 1, $"The setting {section}:MaximumEntries must be at least 1.")
            .Validate(options => options.MaximumDuration > TimeSpan.Zero, $"The setting {section}:MaximumDuration must be positive.")
            .Validate(options => options.PurgeInterval >= BlockListOptions.MinimumPurgeInterval, $"The setting {section}:PurgeInterval must be at least {BlockListOptions.MinimumPurgeInterval}.")
            .ValidateOnStart();
        const string autoBan = AutoBanOptions.SectionName;
        services.AddOptions<AutoBanOptions>()
            .Bind(configuration.GetSection(autoBan))
            .Validate(options => options.LockoutsBeforeBan >= 1, $"The setting {autoBan}:LockoutsBeforeBan must be at least 1.")
            .Validate(options => options.Window > TimeSpan.Zero, $"The setting {autoBan}:Window must be positive.")
            .Validate(options => options.Duration > TimeSpan.Zero, $"The setting {autoBan}:Duration must be positive.")
            .Validate(options => options.TrackedAddresses >= 1, $"The setting {autoBan}:TrackedAddresses must be at least 1.")
            .Validate(options => options.QueueCapacity >= 1, $"The setting {autoBan}:QueueCapacity must be at least 1.")
            .Validate<IOptionsMonitor<BlockListOptions>>(
                (options, blockList) => options.MaximumEntries >= 1 && options.MaximumEntries < blockList.CurrentValue.MaximumEntries,
                $"The setting {autoBan}:MaximumEntries must be at least 1 and below {section}:MaximumEntries, which keeps room for the administrators.")
            .ValidateOnStart();
        services.AddSingleton<IDependentSettingsCheck<BlockListOptions>, BlockListRoomCheck>();
        services.AddSingleton<BlockList>();
        services.AddSingleton<ProtectedNetworks>();
        services.AddSingleton<LockoutReports>();
        services.AddScoped<AutomaticBan>();
        services.AddHostedService<AutoBanWorker>();
        services.AddHostedService<BlockListPurgeWorker>();
        return services;
    }

    public static IApplicationBuilder UseTidholdBlockList(this IApplicationBuilder app) => app.UseMiddleware<BlockListMiddleware>();
}
