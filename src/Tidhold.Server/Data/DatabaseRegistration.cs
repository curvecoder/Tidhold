using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SqliteForge.Data;

namespace Tidhold.Server.Data;

internal static class DatabaseRegistration
{
    public static IServiceCollection AddTidholdDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .Validate(
                options => IsPlainFileName(options.FileName),
                $"The setting {DatabaseOptions.SectionName}:FileName must be a file name without folder, such as tidhold.db.")
            .Validate(
                options => options.BackupsToKeep >= 1,
                $"The setting {DatabaseOptions.SectionName}:BackupsToKeep must be at least 1: the copy made before an update is what allows a rollback.")
            .ValidateOnStart();
        services.AddTidholdIdentitySchema();
        services.AddSingleton<DatabaseLocation>();
        services.AddSingleton<DatabaseBackupWriter>();
        services.AddSingleton<DatabaseBackupRetention>();
        services.AddDbContext<TidholdDbContext>((provider, options) => options
            .UseSqlite(provider.GetRequiredService<DatabaseLocation>().ConnectionString)
            .AddInterceptors((IEnumerable<IInterceptor>)[new SqliteWalConnectionInterceptor(), .. provider.GetServices<IInterceptor>()]));
        services.AddHostedService<DatabaseMigrator>();

        return services;
    }

    /// <summary>Selects the Identity tables of schema version 3, which adds passkeys.</summary>
    public static IServiceCollection AddTidholdIdentitySchema(this IServiceCollection services) =>
        services.Configure<IdentityOptions>(options => options.Stores.SchemaVersion = IdentitySchemaVersions.Version3);

    private static bool IsPlainFileName(string fileName) =>
        !string.IsNullOrWhiteSpace(fileName)
        && string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal)
        && fileName is not ("." or "..");
}
