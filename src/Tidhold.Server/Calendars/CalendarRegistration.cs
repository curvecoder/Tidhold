using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;
using Tidhold.Server.Dav;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Calendars;

internal static class CalendarRegistration
{
    /// <summary>Name of the module in the sign-in state.</summary>
    public const string ModuleName = "calendars";

    private const string AnyPath = "/{**path}";

    public static IServiceCollection AddTidholdCalendars(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = CalendarOptions.SectionName;
        const int smallestBody = 1024;
        services.AddOptions<CalendarOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumCollectionsPerAccount >= 2, $"The setting {section}:MaximumCollectionsPerAccount must be at least 2, for the calendar and the address book made at first use.")
            .Validate(options => options.MaximumObjectsPerCollection >= 1, $"The setting {section}:MaximumObjectsPerCollection must be at least 1.")
            .Validate(options => options.MaximumObjectBytes >= smallestBody, $"The setting {section}:MaximumObjectBytes must be at least {smallestBody}.")
            .Validate(options => options.MaximumRequestBytes >= smallestBody, $"The setting {section}:MaximumRequestBytes must be at least {smallestBody}.")
            .Validate(options => options.MaximumMultigetHrefs >= 1, $"The setting {section}:MaximumMultigetHrefs must be at least 1.")
            .Validate(options => options.MaximumSyncResults >= 1, $"The setting {section}:MaximumSyncResults must be at least 1.")
            .Validate(
                options => options.ObjectsPerRead is >= 1 and <= PimObjectStore.LargestRead,
                $"The setting {section}:ObjectsPerRead must be between 1 and {PimObjectStore.LargestRead}.")
            .Validate(options => options.MaximumImportBytes >= smallestBody, $"The setting {section}:MaximumImportBytes must be at least {smallestBody}.")
            .Validate(options => options.MaximumImportObjects >= 1, $"The setting {section}:MaximumImportObjects must be at least 1.")
            .Validate(options => options.MaximumImportTextBytes >= smallestBody, $"The setting {section}:MaximumImportTextBytes must be at least {smallestBody}.")
            .Validate(options => options.ChangeRetentionDays >= 0, $"The setting {section}:ChangeRetentionDays cannot be negative.")
            .Validate(
                options => options.NameMaximumLength is >= 1 and <= PimConfiguration.StoredNameMaximumLength,
                $"The setting {section}:NameMaximumLength must be between 1 and {PimConfiguration.StoredNameMaximumLength}.")
            .ValidateOnStart();
        services.AddScoped<PimAccessReader>();
        services.AddScoped<PimCollectionStore>();
        services.AddScoped<PimCollectionTrash>();
        services.AddScoped<PimObjectStore>();
        services.AddScoped<PimTargetResolver>();
        services.AddScoped<PimImporter>();
        services.AddScoped<PimImportWriter>();
        return services;
    }

    /// <summary>
    /// Maps the routes when the module and WebDAV are both switched on: calendars and contacts sign in with app passwords.
    /// Switched off, it exposes nothing (ADR 0002).
    /// </summary>
    public static IEndpointRouteBuilder MapTidholdCalendars(this IEndpointRouteBuilder endpoints)
    {
        var services = endpoints.ServiceProvider;
        if (!services.GetRequiredService<IOptions<CalendarOptions>>().Value.Enabled || !services.GetRequiredService<IOptions<DavOptions>>().Value.Enabled)
        {
            return endpoints;
        }

        services.GetRequiredService<EnabledModules>().Add(ModuleName);
        endpoints.MapPimCollectionEndpoints();

        // RFC 6764: a client given the server's address alone finds the principal here, before it signs in.
        endpoints.Map("/.well-known/caldav", RedirectToPrincipal).AllowAnonymous();
        endpoints.Map("/.well-known/carddav", RedirectToPrincipal).AllowAnonymous();

        // Only a password made for calendars and contacts opens them, and a password limited to a folder never is one (ADR 0045).
        var policy = new AuthorizationPolicyBuilder(AppPasswordAuthenticationHandler.SchemeName)
            .RequireAuthenticatedUser()
            .RequireAssertion(authorization => AppPasswordScopes.OpensCalendars(authorization.User))
            .Build();
        foreach (var root in PimPaths.Roots)
        {
            var group = endpoints.MapGroup(root).RequireAuthorization(policy).WithMetadata(new PimBodyLimit(services));
            group.MapMethods(AnyPath, ["OPTIONS"], PimReadEndpoints.Options);
            group.MapMethods(AnyPath, ["PROPFIND"], PimReadEndpoints.PropfindAsync);
            group.MapMethods(AnyPath, ["REPORT"], PimReportEndpoints.ReportAsync);
            group.MapMethods(AnyPath, ["GET", "HEAD"], PimReadEndpoints.GetAsync);
            group.MapMethods(AnyPath, ["PUT"], PimWriteEndpoints.PutAsync);
            group.MapMethods(AnyPath, ["DELETE"], PimWriteEndpoints.DeleteAsync);
            group.MapMethods(AnyPath, ["PROPPATCH"], PimWriteEndpoints.ProppatchAsync);
            group.MapMethods(AnyPath, ["MKCALENDAR", "MKCOL"], PimReadEndpoints.Refused);
            group.MapMethods(AnyPath, ["MOVE", "COPY", "LOCK", "UNLOCK", "POST", "PATCH", "TRACE", "CONNECT"], PimReadEndpoints.NotAllowed);
        }

        return endpoints;
    }

    private static IResult RedirectToPrincipal(HttpContext context) => TypedResults.Redirect(PimPaths.PrincipalHref(context), permanent: true);

    /// <summary>The largest body a request of calendars and contacts may send: an object or an XML request, whichever is larger.</summary>
    private sealed class PimBodyLimit(IServiceProvider services) : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize
        {
            get
            {
                var options = services.GetRequiredService<IOptions<CalendarOptions>>().Value;
                return Math.Max(options.MaximumObjectBytes, options.MaximumRequestBytes);
            }
        }
    }
}
