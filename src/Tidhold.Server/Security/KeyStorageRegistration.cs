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
                management.XmlRepository = new FileSystemXmlRepository(CreateClosedFolder(FolderOf(keys.Value, storage.Value)), loggers));
        services.AddHostedService<KeyFolderStartupCheck>();

        return services;
    }

    /// <summary>
    /// Creates the keys folder for the service account only, whatever the umask, before ASP.NET Core writes the first
    /// key into it: systemd sets 0027, but a server started another way would make it readable by every account.
    /// </summary>
    public static DirectoryInfo CreateClosedFolder(string folder)
    {
        try
        {
            return OperatingSystem.IsWindows()
                ? Directory.CreateDirectory(folder)
                : Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // KeyFolderStartupCheck creates it again and stops the start with a message that names the setting.
            return new DirectoryInfo(folder);
        }
    }

    public static string FolderOf(KeyStorageOptions keys, StorageOptions storage) =>
        string.IsNullOrWhiteSpace(keys.KeysDirectory) ? Path.Combine(storage.DataDirectory, DefaultFolder) : keys.KeysDirectory;
}
