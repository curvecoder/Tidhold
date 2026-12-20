using System.Globalization;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Tidhold.Server.Interface;

/// <summary>Serves the compiled interface (ADR 0001) with the caching each kind of file allows.</summary>
internal static class InterfaceFilesRegistration
{
    // Folder where the interface build writes the files whose names carry a hash of their content (web/vite.config.ts).
    private const string HashedFolder = "/assets";

    public static IServiceCollection AddTidholdInterface(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = InterfaceOptions.SectionName;
        services.AddOptions<InterfaceOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.AssetCacheDuration > TimeSpan.Zero, $"The setting {section}:AssetCacheDuration must be greater than zero.")
            .ValidateOnStart();
        return services;
    }

    /// <summary>The interface files are public; served before authorization, which otherwise applies the session requirement to them too.</summary>
    public static IApplicationBuilder UseTidholdInterfaceFiles(this WebApplication app)
    {
        app.UseDefaultFiles();
        return app.UseStaticFiles(FileOptions(app));
    }

    /// <summary>Any other path opens the interface, which routes in the URL fragment (ADR 0007).</summary>
    public static IEndpointConventionBuilder MapTidholdInterfaceFallback(this WebApplication app) =>
        app.MapFallbackToFile("index.html", FileOptions(app)).AllowAnonymous();

    private static StaticFileOptions FileOptions(WebApplication app)
    {
        var assetCache = app.Services.GetRequiredService<IOptions<InterfaceOptions>>().Value.AssetCacheDuration;
        var hashedFiles = $"public, max-age={((long)assetCache.TotalSeconds).ToString(CultureInfo.InvariantCulture)}, immutable";
        return new StaticFileOptions
        {
            OnPrepareResponse = context => context.Context.Response.Headers[HeaderNames.CacheControl] =
                context.Context.Request.Path.StartsWithSegments(HashedFolder, StringComparison.Ordinal)
                    ? hashedFiles

                    // The page names the hashed files of its release: checked on every visit, so an update reaches the
                    // browser at once. The other files keep their names across releases.
                    : "no-cache",
        };
    }
}
