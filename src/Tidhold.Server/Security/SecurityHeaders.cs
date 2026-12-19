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

            return next(context);
        });
    }
}
