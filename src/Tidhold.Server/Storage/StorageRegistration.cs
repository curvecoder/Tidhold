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
            .ValidateOnStart();

        return services;
    }
}
