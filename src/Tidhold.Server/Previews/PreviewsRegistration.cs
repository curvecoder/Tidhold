using Microsoft.Extensions.Options;
using Tidhold.Server.Api;

namespace Tidhold.Server.Previews;

/// <summary>Settings, services and routes of the previews module (thumbnails and document previews, ADR 0011).</summary>
internal static class PreviewsRegistration
{
    public static IServiceCollection AddTidholdPreviews(this IServiceCollection services, IConfiguration configuration)
    {
        AddThumbnailsSettings(services, configuration);
        AddPreviewsSettings(services, configuration);
        services.AddSingleton<PreviewCache>();
        services.AddKeyedSingleton(ThumbnailMaker.GateKey, (provider, _) =>
        {
            var settings = provider.GetRequiredService<IOptions<ThumbnailsOptions>>().Value;
            return new WorkGate(settings.MaximumConcurrent, settings.MaximumWaiting);
        });
        services.AddSingleton<PreviewFailureRecord>();
        services.AddSingleton<ThumbnailProcess>();
        services.AddSingleton<ThumbnailMaker>();
        services.AddKeyedSingleton(DocumentPreviewer.GateKey, (provider, _) =>
        {
            var settings = provider.GetRequiredService<IOptions<PreviewsOptions>>().Value;
            return new WorkGate(settings.MaximumConcurrentConversions, settings.MaximumWaiting);
        });
        services.AddSingleton<IDocumentConverter, LibreOfficeConverter>();
        services.AddSingleton<DocumentPreviewer>();
        services.AddHostedService<PreviewCacheTrimmer>();
        return services;
    }

    /// <summary>Settings of the thumbnails, checked at start.</summary>
    private static void AddThumbnailsSettings(IServiceCollection services, IConfiguration configuration)
    {
        const string section = ThumbnailsOptions.SectionName;
        services.AddOptions<ThumbnailsOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.Size is >= 16 and <= 2048, $"The setting {section}:Size must be between 16 and 2048.")
            .Validate(options => options.Quality is >= 1 and <= 100, $"The setting {section}:Quality must be between 1 and 100.")
            .Validate(options => options.Extensions.All(extension => extension.StartsWith('.')), $"The setting {section}:Extensions must list extensions that start with a dot.")
            .Validate(options => options.SourceMaximumBytes >= 1, $"The setting {section}:SourceMaximumBytes must be at least 1.")
            .Validate(options => options.MaximumPixels >= 1, $"The setting {section}:MaximumPixels must be at least 1.")
            .Validate(options => options.MaximumConcurrent >= 1, $"The setting {section}:MaximumConcurrent must be at least 1.")
            .Validate(options => options.MaximumWaiting >= 0, $"The setting {section}:MaximumWaiting must be at least 0.")
            .Validate(options => options.BusyRetryAfter > TimeSpan.Zero, $"The setting {section}:BusyRetryAfter must be greater than zero.")
            .Validate(options => options.LibvipsThreads >= 1, $"The setting {section}:LibvipsThreads must be at least 1.")
            .Validate(options => options.CacheMaximumBytes >= 0, $"The setting {section}:CacheMaximumBytes must be at least 0.")
            .Validate(options => options.CacheTrimInterval > TimeSpan.Zero, $"The setting {section}:CacheTrimInterval must be greater than zero.")
            .Validate(options => options.Timeout > TimeSpan.Zero, $"The setting {section}:Timeout must be greater than zero.")
            .Validate(options => options.OutputMaximumBytes > 0, $"The setting {section}:OutputMaximumBytes must be greater than zero.")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.SandboxCommand) || (Path.IsPathFullyQualified(options.SandboxCommand) && File.Exists(options.SandboxCommand)),
                $"The setting {section}:SandboxCommand must be the full path of the sandbox wrapper, or be empty to run the thumbnail process without one.")
            .ValidateOnStart();
    }

    /// <summary>Settings of the document previews, checked at start.</summary>
    private static void AddPreviewsSettings(IServiceCollection services, IConfiguration configuration)
    {
        const string previews = PreviewsOptions.SectionName;
        services.AddOptions<PreviewsOptions>()
            .Bind(configuration.GetSection(previews))
            .Validate(
                options => options.PdfExtensions.Concat(options.ConvertedExtensions).All(extension => extension.StartsWith('.')),
                $"The settings {previews}:PdfExtensions and ConvertedExtensions must list extensions that start with a dot.")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.LibreOfficePath) || (Path.IsPathFullyQualified(options.LibreOfficePath) && File.Exists(options.LibreOfficePath)),
                $"The setting {previews}:LibreOfficePath must be the full path of the LibreOffice program (soffice), or be empty to turn conversions off.")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.CacheDirectory) || Path.IsPathFullyQualified(options.CacheDirectory),
                $"The setting {previews}:CacheDirectory must be a full path, or be empty for the cache folder of the data directory.")
            .Validate(options => options.ConversionTimeout > TimeSpan.Zero, $"The setting {previews}:ConversionTimeout must be greater than zero.")
            .Validate(options => options.MaximumConcurrentConversions >= 1, $"The setting {previews}:MaximumConcurrentConversions must be at least 1.")
            .Validate(options => options.MaximumWaiting >= 0, $"The setting {previews}:MaximumWaiting must be at least 0.")
            .Validate(options => options.BusyRetryAfter > TimeSpan.Zero, $"The setting {previews}:BusyRetryAfter must be greater than zero.")
            .Validate(options => options.SourceMaximumBytes >= 1, $"The setting {previews}:SourceMaximumBytes must be at least 1.")
            .Validate(options => options.OutputMaximumBytes >= 1, $"The setting {previews}:OutputMaximumBytes must be at least 1.")
            .Validate(options => options.CacheMaximumBytes >= 0, $"The setting {previews}:CacheMaximumBytes must be at least 0.")
            .ValidateOnStart();
    }

    // Bound like the security headers: the defaults stay unless a key replaces or removes one.
    /// <summary>Content types of the files the browser shows or plays in place (ADR 0033).</summary>
    public static void AddTidholdMediaTypes(this IServiceCollection services, IConfiguration configuration) =>
        services.AddOptions<MediaTypesOptions>()
            .Configure(options => configuration.GetSection(MediaTypesOptions.SectionName).Bind(options.Types))
            .PostConfigure(options =>
            {
                // An empty value removes an extension the defaults list.
                foreach (var removed in options.Types.Where(type => string.IsNullOrWhiteSpace(type.Value)).Select(type => type.Key).ToList())
                {
                    options.Types.Remove(removed);
                }
            })
            .Validate(
                options => options.Types.All(type => type.Key.StartsWith('.') && MediaTypesOptions.IsPlayable(type.Value)),
                $"The setting {MediaTypesOptions.SectionName} must map extensions that start with a dot to image, video or audio types, never SVG.")
            .ValidateOnStart();

    public static IEndpointRouteBuilder MapTidholdPreviews(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/files/thumbnail", PreviewEndpoints.ThumbnailAsync).RequireAuthorization().RequireScope(ApiScopes.FilesRead);
        endpoints.MapGet("/api/files/preview", PreviewEndpoints.PreviewAsync).RequireAuthorization().RequireScope(ApiScopes.FilesRead);
        endpoints.MapGet("/api/files/media", MediaEndpoints.MediaAsync).RequireAuthorization().RequireScope(ApiScopes.FilesRead);
        endpoints.MapGet("/api/previews/capabilities", PreviewEndpoints.Capabilities).RequireAuthorization().CookieOnly();
        return endpoints;
    }
}
