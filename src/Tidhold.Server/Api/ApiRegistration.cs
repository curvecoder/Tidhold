using Microsoft.AspNetCore.Authentication;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Api;

/// <summary>Settings, services and routes of the API tokens and of the stable API under <c>/api/v1</c> (ADR 0041).</summary>
internal static class ApiRegistration
{
    /// <summary>Name of the OpenAPI document of the stable API.</summary>
    public const string DocumentName = "api-v1";

    public static IServiceCollection AddTidholdApi(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = ApiTokenOptions.SectionName;
        services.AddOptions<ApiTokenOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumPerAccount >= 1, $"The setting {section}:MaximumPerAccount must be at least 1.")
            .Validate(options => options.MaximumLifetimeDays is >= 1 and <= MaximumLifetimeDays, $"The setting {section}:MaximumLifetimeDays must be between 1 and {MaximumLifetimeDays}.")
            .Validate(
                options => options.NameMaximumLength is >= 1 and <= ApiTokenConfiguration.StoredNameMaximumLength,
                $"The setting {section}:NameMaximumLength must be between 1 and {ApiTokenConfiguration.StoredNameMaximumLength}.")
            .Validate(options => options.MaximumNetworks is >= 1 and <= MaximumNetworks, $"The setting {section}:MaximumNetworks must be between 1 and {MaximumNetworks}.")
            .Validate(options => options.LastUsedUpdateInterval >= TimeSpan.Zero, $"The setting {section}:LastUsedUpdateInterval cannot be negative.")
            .ValidateOnStart();
        services.AddScoped<ApiTokenStore>();
        services.AddSingleton<ApiTokenRequestValidator>();
        services.AddScoped<StatusReader>();
        services.AddSingleton<StableApiDocument>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(ApiTokenAuthenticationHandler.SchemeName, _ => { });
        services.AddOpenApi(DocumentName, options =>
        {
            options.ShouldInclude = description => description.ActionDescriptor.EndpointMetadata.OfType<RequiredApiScope>().Any();
            options.AddOperationTransformer<ProblemResponses>();
            options.AddDocumentTransformer((document, _, _) =>
            {
                StableApiDocument.Shape(document);
                return Task.CompletedTask;
            });
        });
        return services;
    }

    public static IEndpointRouteBuilder MapTidholdApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapApiTokenEndpoints();
        endpoints.MapStatusEndpoints();

        // Public, like the source code it describes: it names routes and fields, never a secret or a user (ADR 0041).
        endpoints.MapGet(ApiVersionPaths.DocumentPath.Value ?? string.Empty, (HttpContext context, StableApiDocument document) => document.WriteAsync(context))
            .AllowAnonymous()
            .CookieOnly()
            .ExcludeFromDescription();
        return endpoints;
    }

    // An IPv6 network is one entry: 64 entries cover any home network many times over, and keep a token row small.
    private const int MaximumNetworks = 64;

    // Ten years: a longer token is a token without end, which ADR 0041 rules out.
    private const int MaximumLifetimeDays = 3650;
}
