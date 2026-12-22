using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Accounts;
using Tidhold.Server.Api;
using Tidhold.Server.Data;

namespace Tidhold.Server.Links;

internal static class PublicLinksRegistration
{
    public static IServiceCollection AddTidholdPublicLinks(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = PublicLinksOptions.SectionName;
        services.AddOptions<PublicLinksOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumLifetime > TimeSpan.Zero, $"The setting {section}:MaximumLifetime must be greater than zero.")
            .Validate(
                options => options.DefaultLifetime.TotalDays >= 1 && options.DefaultLifetime <= options.MaximumLifetime,
                $"The setting {section}:DefaultLifetime must be at least one day and at most MaximumLifetime.")
            .Validate(options => options.PasswordMinimumLength >= 1, $"The setting {section}:PasswordMinimumLength must be at least 1.")
            .Validate(options => options.PasswordMaximumLength >= options.PasswordMinimumLength, $"The setting {section}:PasswordMaximumLength must be at least PasswordMinimumLength.")
            .Validate(options => options.MaximumDownloadLimit >= 1, $"The setting {section}:MaximumDownloadLimit must be at least 1.")
            .Validate(options => options.MaximumLinksPerUser >= 1, $"The setting {section}:MaximumLinksPerUser must be at least 1.")
            .Validate(options => options.MaximumListedLinks >= 1, $"The setting {section}:MaximumListedLinks must be at least 1.")
            .Validate(options => options.UnlockLifetime > TimeSpan.Zero, $"The setting {section}:UnlockLifetime must be greater than zero.")
            .Validate(options => options.UnlockMaxFailures >= 1, $"The setting {section}:UnlockMaxFailures must be at least 1.")
            .Validate(options => options.UnlockLockoutDuration > TimeSpan.Zero, $"The setting {section}:UnlockLockoutDuration must be greater than zero.")
            .Validate(options => options.TrackedLinks >= 1, $"The setting {section}:TrackedLinks must be at least 1.")
            .Validate(options => options.MaximumDropMegabytes >= 1, $"The setting {section}:MaximumDropMegabytes must be at least 1.")
            .Validate(options => options.MaximumDropFiles >= 1, $"The setting {section}:MaximumDropFiles must be at least 1.")
            .Validate(options => options.MaximumDropFilesPerLink >= options.MaximumDropFiles, $"The setting {section}:MaximumDropFilesPerLink must be at least {section}:MaximumDropFiles.")
            .Validate(options => options.MaximumConcurrentDropsPerLink >= 1, $"The setting {section}:MaximumConcurrentDropsPerLink must be at least 1.")
            .Validate(options => options.UnlockFormMaximumBytes >= 64, $"The setting {section}:UnlockFormMaximumBytes must be at least 64.")
            .Validate(
                options => options.ExpiredLinkRetention >= TimeSpan.Zero && options.ExpiredLinkRetention <= PublicLinksOptions.MaximumExpiredLinkRetention,
                $"The setting {section}:ExpiredLinkRetention must be between zero and {PublicLinksOptions.MaximumExpiredLinkRetention.TotalDays} days.")
            .Validate(
                options => options.ExpiredLinkCleanupInterval >= PublicLinksOptions.MinimumExpiredLinkCleanupInterval,
                $"The setting {section}:ExpiredLinkCleanupInterval must be at least one minute.")
            .Validate(options => options.ExpiredLinkCleanupBatchSize is >= 1 and <= 100000, $"The setting {section}:ExpiredLinkCleanupBatchSize must be between 1 and 100000.")
            .ValidateOnStart();
        services.AddSingleton<PublicLinkUnlock>();
        services.AddSingleton<PublicLinkPasswordGuard>();
        services.AddScoped<PublicLinkReader>();
        services.AddScoped<PublicLinkVisit>();
        services.AddScoped<DropReceiver>();
        services.AddScoped<ExpiredLinkPurger>();
        services.AddHostedService<ExpiredLinkCleanupWorker>();
        return services;
    }

    public static IEndpointRouteBuilder MapTidholdPublicLinks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/links", PublicLinkEndpoints.ListAsync).RequireAuthorization().RequireScope(ApiScopes.SharesRead).Produces<IReadOnlyList<LinkSummary>>();
        endpoints.MapGet("/api/links/limits", PublicLinkEndpoints.Limits).RequireAuthorization().CookieOnly();
        endpoints.MapGet("/api/links/overview", PublicLinkOverviewEndpoints.OverviewAsync).RequireAuthorization().CookieOnly();
        endpoints.MapPut("/api/links/{id:guid}/expiry", PublicLinkOverviewEndpoints.ExtendAsync)
            .RequireAuthorization().WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider)).CookieOnly();
        endpoints.MapPost("/api/links", PublicLinkEndpoints.CreateAsync).RequireAuthorization().WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider)).CookieOnly();
        endpoints.MapDelete("/api/links/{id:guid}", PublicLinkEndpoints.RevokeAsync).RequireAuthorization().CookieOnly();

        // Visitors have no account. These routes are public by design and protected by the token, the password and the
        // password locks. The password form needs no anti-forgery token: there is no session to ride on. It refuses posts
        // from other sites instead, which could otherwise make a visitor's address fail passwords and get it locked.
        endpoints.MapGet("/s/{token}", PublicLinkPages.ShowAsync).AllowAnonymous();
        endpoints.MapGet("/s/{token}/download", PublicLinkPages.DownloadAsync).AllowAnonymous();
        endpoints.MapGet("/s/{token}/archive", PublicLinkPages.ArchiveAsync).AllowAnonymous();
        endpoints.MapGet("/s/{token}/media", PublicLinkMedia.MediaAsync).AllowAnonymous();
        endpoints.MapGet("/s/{token}/thumbnail", PublicLinkMedia.ThumbnailAsync).AllowAnonymous();
        endpoints.MapPost("/s/{token}/unlock", PublicLinkPages.UnlockAsync).AllowAnonymous().DisableAntiforgery();

        // Same protection as the password form: no session, so no anti-forgery token, and posts from other sites refused.
        endpoints.MapPost("/s/{token}/drop", PublicLinkDrop.ReceiveAsync).AllowAnonymous().DisableAntiforgery().WithMetadata(new DropSizeLimit(endpoints.ServiceProvider));
        return endpoints;
    }
}
