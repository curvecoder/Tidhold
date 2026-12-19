using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Blocking;
using Tidhold.Server.Files;
using Tidhold.Server.Groups;

namespace Tidhold.Server.Administration;

/// <summary>Settings, services and routes of the administration under <c>/api/admin</c>.</summary>
internal static class AdministrationRegistration
{
    public static IServiceCollection AddTidholdAdministration(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = AdministrationOptions.SectionName;
        services.AddOptions<AdministrationOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(
                options => options.AllowedNetworks.All(AdministrationNetworks.IsValid),
                $"Every entry of the setting {section}:AllowedNetworks must be a network in CIDR form, such as 192.168.1.0/24.")
            .ValidateOnStart();

        services.AddSingleton(provider => new AdministrationNetworks(provider.GetRequiredService<IOptions<AdministrationOptions>>().Value.AllowedNetworks));
        services.AddScoped<AdministrationAccess>();
        services.AddScoped<UserAccountChanges>();
        services.AddScoped<UserSummaryReader>();
        return services;
    }

    public static IEndpointRouteBuilder MapTidholdAdministration(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/admin")
            .WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider))
            .AddEndpointFilter<AdministrationAccess>()
            .MapUserAdministrationEndpoints()
            .MapGroupAdministrationEndpoints()
            .MapBlockListEndpoints()
            .MapStorageLocationEndpoints()
            .MapHomeMoveEndpoints();

        return endpoints;
    }
}
