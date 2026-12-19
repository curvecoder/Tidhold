namespace Tidhold.Server.Storage;

internal static class StorageRegistration
{
    public static IServiceCollection AddTidholdStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.DataDirectory),
                $"The setting {StorageOptions.SectionName}:DataDirectory is required: set it to the folder where Tidhold keeps its data.")
            .Validate(
                options => options.MinimumFreeSpaceMegabytes >= 0,
                $"The setting {StorageOptions.SectionName}:MinimumFreeSpaceMegabytes cannot be negative.")
            .ValidateOnStart();
        services.AddSingleton<IFreeSpaceReader, MountedDriveFreeSpaceReader>();
        services.AddHostedService<DataDirectoryStartupCheck>();
        const string files = Files.FilesOptions.SectionName;
        services.AddOptions<Files.FilesOptions>()
            .Bind(configuration.GetSection(files))
            .Validate(options => options.MaximumPathLength is >= 1 and <= 32767, $"The setting {files}:MaximumPathLength must be between 1 and 32767.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.DefaultLocationFolder), $"The setting {files}:DefaultLocationFolder is required.")
            .Validate(options => options.LocationNameMaximumLength is >= 1 and <= 64, $"The setting {files}:LocationNameMaximumLength must be between 1 and 64.")
            .Validate(
                options => options.DefaultLocationName.Trim().Length is >= 1 && options.DefaultLocationName.Trim().Length <= options.LocationNameMaximumLength,
                $"The setting {files}:DefaultLocationName must have 1 to LocationNameMaximumLength characters.")
            .ValidateOnStart();
        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<Files.FilesOptions>>().Value;
            return new Files.FileNameRules(settings.PortableNames, settings.MaximumPathLength, OperatingSystem.IsWindows());
        });
        services.AddScoped<Files.StorageLocationCatalog>();
        services.AddScoped<Files.FileAccessPolicy>();

        return services;
    }
}
