using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Security;

internal static class SecurityHeaders
{
    public static IServiceCollection AddTidholdSecurityHeaders(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SecurityHeadersOptions>()
            .Configure(options => configuration.GetSection(SecurityHeadersOptions.SectionName).Bind(options.Headers));
        services.AddOptions<HstsSettings>()
            .Bind(configuration.GetSection(HstsSettings.SectionName))
            .Validate(settings => settings.MaxAge > TimeSpan.Zero, $"The setting {HstsSettings.SectionName}:MaxAge must be greater than zero.")
            .ValidateOnStart();
        services.AddOptions<HstsOptions>()
            .Configure<IOptions<HstsSettings>>((hsts, settings) =>
            {
                hsts.MaxAge = settings.Value.MaxAge;
                hsts.IncludeSubDomains = settings.Value.IncludeSubDomains;
                hsts.Preload = settings.Value.Preload;
            });

        return services;
    }

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        var headers = app.ApplicationServices.GetRequiredService<IOptions<SecurityHeadersOptions>>().Value.Headers
            .Where(header => !string.IsNullOrWhiteSpace(header.Value))
            .ToArray();

        return app.Use(next => context =>
        {
            foreach (var (name, value) in headers)
            {
                context.Response.Headers[name] = value;
            }

            // API answers hold private data that no browser or shared proxy may keep; a route that chose its own caching
            // (thumbnails) keeps it, since the header is only added when the response starts without one.
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.OnStarting(() =>
                {
                    if (string.IsNullOrEmpty(context.Response.Headers.CacheControl))
                    {
                        context.Response.Headers.CacheControl = "no-store";
                    }

                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
    }
}
