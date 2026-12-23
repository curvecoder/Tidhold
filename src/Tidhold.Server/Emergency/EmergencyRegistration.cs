using Tidhold.Server.Hosting;

namespace Tidhold.Server.Emergency;

/// <summary>Settings and services of the lockdown and of the recovery of an administrator (ADR 0040).</summary>
internal static class EmergencyRegistration
{
    public static IServiceCollection AddTidholdEmergency(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = EmergencyOptions.SectionName;
        services.AddOptions<EmergencyOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => RequestFileName.IsPlain(options.LockdownRequestFile), $"The setting {section}:LockdownRequestFile must be a file name, without a folder, inside the data directory.")
            .Validate(
                options => RequestFileName.IsPlain(options.AdministratorRecoveryRequestFile),
                $"The setting {section}:AdministratorRecoveryRequestFile must be a file name, without a folder, inside the data directory.")
            .Validate(options => options.MaximumRecoveryLinkLifetime > TimeSpan.Zero, $"The setting {section}:MaximumRecoveryLinkLifetime must be greater than zero.")
            .ValidateOnStart();
        services.AddRequestFileAuthorCheck();
        services.AddScoped<LockdownState>();
        services.AddScoped<AdministratorRecoveryNotice>();

        // Registered after the database migration, so that the tables they change exist. The lockdown comes first: it revokes
        // the account links, and the recovery link of the same start must survive it.
        services.AddSingleton<LockdownRequest>();
        services.AddHostedService(provider => provider.GetRequiredService<LockdownRequest>());
        services.AddSingleton<AdministratorRecoveryRequest>();
        services.AddHostedService(provider => provider.GetRequiredService<AdministratorRecoveryRequest>());
        return services;
    }
}
