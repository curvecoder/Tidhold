using Tidhold.Server.Hosting;

namespace Tidhold.Server.Nextcloud;

/// <summary>Settings and services of the migration from Nextcloud (ADR 0052).</summary>
internal static class MigrationRegistration
{
    public static IServiceCollection AddTidholdMigration(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = MigrationOptions.SectionName;
        services.AddOptions<MigrationOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(
                options => RequestFileName.IsPlain(options.NextcloudImportRequestFile),
                $"The setting {section}:NextcloudImportRequestFile must be a file name, without a folder, inside the data directory.")
            .Validate(options => options.MaximumRequestBytes > 0, $"The setting {section}:MaximumRequestBytes must be a number of bytes above zero.")
            .ValidateOnStart();
        services.AddRequestFileAuthorCheck();

        // Registered after the emergency requests: an account a lockdown or a recovery names is settled before an import.
        services.AddSingleton<NextcloudImportRequest>();
        services.AddHostedService(provider => provider.GetRequiredService<NextcloudImportRequest>());
        return services;
    }
}
