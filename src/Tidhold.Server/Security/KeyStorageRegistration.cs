using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Security;

internal static class KeyStorageRegistration
{
    /// <summary>
    /// Every release must read what the previous one protected. ASP.NET Core otherwise isolates keys by the content
    /// root, and each release runs from its own folder (ADR 0012), so an update or a rollback would sign everyone out.
    /// Changing this name has the same effect: it is an invariant, not a setting.
    /// </summary>
    private const string ApplicationName = "Tidhold";

    private const string DefaultFolder = "keys";

    public static IServiceCollection AddTidholdKeyStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<KeyStorageOptions>()
            .Bind(configuration.GetSection(KeyStorageOptions.SectionName))
            .Validate(
                options => string.IsNullOrWhiteSpace(options.KeysDirectory) || Path.IsPathFullyQualified(options.KeysDirectory),
                $"The setting {KeyStorageOptions.SectionName}:KeysDirectory must be an absolute path, or empty for the keys folder of the data directory.")
            .ValidateOnStart();
        services.AddDataProtection().SetApplicationName(ApplicationName);
        services.AddOptions<KeyManagementOptions>()
            .Configure<IOptions<KeyStorageOptions>, IOptions<StorageOptions>, ILoggerFactory>((management, keys, storage, loggers) =>
                management.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(FolderOf(keys.Value, storage.Value)), loggers));
        services.AddHostedService<KeyFolderStartupCheck>();

        return services;
    }

    public static string FolderOf(KeyStorageOptions keys, StorageOptions storage) =>
        string.IsNullOrWhiteSpace(keys.KeysDirectory) ? Path.Combine(storage.DataDirectory, DefaultFolder) : keys.KeysDirectory;
}
