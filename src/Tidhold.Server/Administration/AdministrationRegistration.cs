using Microsoft.Extensions.Options;
using Tidhold.Server.Access;
using Tidhold.Server.Accounts;
using Tidhold.Server.Api;
using Tidhold.Server.Blocking;
using Tidhold.Server.Emergency;
using Tidhold.Server.Files;
using Tidhold.Server.Groups;
using Tidhold.Server.Operations;
using Tidhold.Server.Settings;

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

        // The document generator is always registered and only mapped when the setting allows it, so the two never disagree.
        services.AddOptions<ApiDocumentOptions>().Bind(configuration.GetSection(ApiDocumentOptions.SectionName));
        services.AddOpenApi(options => options.AddOperationTransformer<Api.ProblemResponses>());

        services.AddSingleton(provider => new AdministrationNetworks(provider.GetRequiredService<IOptions<AdministrationOptions>>().Value.AllowedNetworks));
        services.AddScoped<AdministrationAccess>();
        services.AddScoped<LastAdministratorCheck>();
        services.AddScoped<UserAccountChanges>();
        services.AddScoped<AccountDeletionService>();
        services.AddScoped<UserSummaryReader>();
        return services;
    }

    public static IEndpointRouteBuilder MapTidholdAdministration(this IEndpointRouteBuilder endpoints)
    {
        var administration = endpoints.MapGroup("/api/admin")
            .WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider))
            .CookieOnly()
            .AddEndpointFilter<AdministrationAccess>();
        administration
            .MapUserAdministrationEndpoints()
            .MapGroupAdministrationEndpoints()
            .MapBlockListEndpoints()
            .MapAllowedNetworksEndpoints()
            .MapLockdownEndpoints()
            .MapStorageLocationEndpoints()
            .MapHomeMoveEndpoints()
            .MapOperationsEndpoints()
            .MapSettingsEndpoints()
            .MapServiceAccountEndpoints();

        if (endpoints.ServiceProvider.GetRequiredService<IOptions<ApiDocumentOptions>>().Value.Enabled)
        {
            administration.MapOpenApi("/openapi.json");
        }

        return endpoints;
    }
}
