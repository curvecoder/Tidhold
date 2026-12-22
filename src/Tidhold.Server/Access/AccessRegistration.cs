using Tidhold.Server.Hosting;

namespace Tidhold.Server.Access;

/// <summary>Settings, services and middleware of the allowed networks (ADR 0039).</summary>
internal static class AccessRegistration
{
    public static IServiceCollection AddTidholdAllowedNetworks(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = AllowedNetworksOptions.SectionName;
        services.AddOptions<AllowedNetworksOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumEntries >= 1, $"The setting {section}:MaximumEntries must be at least 1.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.ClearRequestFile), $"The setting {section}:ClearRequestFile must name a file.")
            .ValidateOnStart();
        services.AddSingleton<AllowedNetworkLists>();
        services.AddScoped<AllowedNetworksEditor>();

        // Registered after the database migration, so that the lists it empties exist.
        services.AddRequestFileAuthorCheck();
        services.AddSingleton<AllowedNetworksClearRequest>();
        services.AddHostedService(provider => provider.GetRequiredService<AllowedNetworksClearRequest>());
        return services;
    }

    /// <summary>Right after the block list, so that a client outside the signed-in area networks gets no further work either.</summary>
    public static IApplicationBuilder UseTidholdSignedInArea(this IApplicationBuilder app) => app.UseMiddleware<SignedInAreaMiddleware>();
}
