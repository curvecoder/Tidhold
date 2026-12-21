using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Files;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Dav;

internal static class DavRegistration
{
    /// <summary>Name of the module in the sign-in state.</summary>
    public const string ModuleName = "dav";

    public static IServiceCollection AddTidholdDav(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = DavOptions.SectionName;
        services.AddOptions<DavOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumAppPasswords >= 1, $"The setting {section}:MaximumAppPasswords must be at least 1.")
            .Validate(
                options => options.NameMaximumLength is >= 1 and <= AppPasswordConfiguration.StoredNameMaximumLength,
                $"The setting {section}:NameMaximumLength must be between 1 and {AppPasswordConfiguration.StoredNameMaximumLength}.")
            .Validate(options => options.LastUsedUpdateInterval >= TimeSpan.Zero, $"The setting {section}:LastUsedUpdateInterval cannot be negative.")
            .Validate(options => options.MaximumListingEntries >= 1, $"The setting {section}:MaximumListingEntries must be at least 1.")
            .Validate(options => options.LockTimeout.TotalSeconds >= 1, $"The setting {section}:LockTimeout must be at least one second.")
            .Validate(
                options => options.Realm.Length > 0 && options.Realm.All(character => character is >= ' ' and <= '~' and not '"' and not '\\'),
                $"The setting {section}:Realm must be printable ASCII text without quotes or backslashes.")
            .ValidateOnStart();
        services.AddScoped<AppPasswordStore>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, AppPasswordAuthenticationHandler>(AppPasswordAuthenticationHandler.SchemeName, _ => { });
        return services;
    }

    /// <summary>
    /// Signs <c>/dav/</c> requests in with their app password alone, before the rate limiter so that they count against
    /// their account; a session cookie sent along is dropped, so it never opens WebDAV.
    /// </summary>
    public static IApplicationBuilder UseTidholdDavSignIn(this IApplicationBuilder app)
    {
        if (!app.ApplicationServices.GetRequiredService<IOptions<DavOptions>>().Value.Enabled)
        {
            return app;
        }

        return app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(DavPaths.Root, StringComparison.OrdinalIgnoreCase))
            {
                var result = await context.AuthenticateAsync(AppPasswordAuthenticationHandler.SchemeName).ConfigureAwait(false);
                context.User = result.Principal ?? new ClaimsPrincipal(new ClaimsIdentity());
            }

            await next(context).ConfigureAwait(false);
        });
    }

    /// <summary>Maps the routes when the module is switched on; switched off, it exposes nothing (ADR 0002).</summary>
    public static IEndpointRouteBuilder MapTidholdDav(this IEndpointRouteBuilder endpoints)
    {
        if (!endpoints.ServiceProvider.GetRequiredService<IOptions<DavOptions>>().Value.Enabled)
        {
            return endpoints;
        }

        endpoints.ServiceProvider.GetRequiredService<EnabledModules>().Add(ModuleName);
        endpoints.MapAppPasswordEndpoints();
        var policy = new AuthorizationPolicyBuilder(AppPasswordAuthenticationHandler.SchemeName).RequireAuthenticatedUser().Build();
        var dav = endpoints.MapGroup(DavPaths.Root).RequireAuthorization(policy).WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider));
        const string anyPath = "/{**path}";
        dav.MapMethods(anyPath, ["OPTIONS"], DavReadEndpoints.Options);
        dav.MapMethods(anyPath, ["PROPFIND"], DavReadEndpoints.PropfindAsync);
        dav.MapMethods(anyPath, ["GET", "HEAD"], DavReadEndpoints.GetAsync);
        dav.MapMethods(anyPath, ["PROPPATCH"], DavReadEndpoints.ProppatchAsync);
        dav.MapMethods(anyPath, ["LOCK"], DavReadEndpoints.LockAsync);
        dav.MapMethods(anyPath, ["UNLOCK"], DavReadEndpoints.Unlock);
        dav.MapMethods(anyPath, ["PUT"], DavWriteEndpoints.PutAsync).WithMetadata(new UploadSizeLimit(endpoints.ServiceProvider));
        dav.MapMethods(anyPath, ["DELETE"], DavWriteEndpoints.DeleteAsync);
        dav.MapMethods(anyPath, ["MKCOL"], DavWriteEndpoints.MkcolAsync);
        dav.MapMethods(anyPath, ["MOVE"], DavTransferEndpoints.MoveAsync);
        dav.MapMethods(anyPath, ["COPY"], DavTransferEndpoints.CopyAsync);
        dav.MapMethods(anyPath, ["POST", "PATCH", "TRACE", "CONNECT"], DavReadEndpoints.NotAllowed);
        return endpoints;
    }
}
