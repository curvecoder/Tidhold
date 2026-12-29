using Microsoft.Extensions.Options;
using Tidhold.Server.Activity;
using Tidhold.Server.Api;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Files;

/// <summary>Settings, services and routes of the files module.</summary>
internal static class FilesRegistration
{
    public static IServiceCollection AddTidholdFiles(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = FilesOptions.SectionName;
        services.AddOptions<FilesOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumPathLength is >= 1 and <= 32767, $"The setting {section}:MaximumPathLength must be between 1 and 32767.")
            .Validate(options => options.MaximumUploadBytes >= 1, $"The setting {section}:MaximumUploadBytes must be at least 1.")
            .Validate(options => options.TransferBufferBytes is >= 4096 and <= 4194304, $"The setting {section}:TransferBufferBytes must be between 4096 and 4194304.")
            .Validate(options => options.MaximumListingEntries >= 1, $"The setting {section}:MaximumListingEntries must be at least 1.")
            .Validate(options => options.FlushToDiskBytes is >= 65536 and <= 1073741824, $"The setting {section}:FlushToDiskBytes must be between 65536 and 1073741824.")
            .Validate(options => options.FreeSpaceCheckBytes >= 1, $"The setting {section}:FreeSpaceCheckBytes must be at least 1.")
            .Validate(options => options.MaximumConcurrentUploadsPerUser >= 1, $"The setting {section}:MaximumConcurrentUploadsPerUser must be at least 1.")
            .Validate(
                options => IsStrictlyInside(configuration[$"{StorageOptions.SectionName}:DataDirectory"], options.DefaultLocationFolder),
                $"The setting {section}:DefaultLocationFolder must name a folder inside {StorageOptions.SectionName}:DataDirectory.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.HomeArchiveName) && options.HomeArchiveName.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0,
                $"The setting {section}:HomeArchiveName must be a file name without a path.")
            .Validate(options => Enum.IsDefined(options.ArchiveCompressionLevel), $"The setting {section}:ArchiveCompressionLevel must be Fastest, Optimal, SmallestSize or NoCompression.")
            .Validate(options => options.LocationNameMaximumLength is >= 1 and <= 64, $"The setting {section}:LocationNameMaximumLength must be between 1 and 64.")
            .Validate(
                options => options.DefaultLocationName.Trim().Length >= 1 && options.DefaultLocationName.Trim().Length <= options.LocationNameMaximumLength,
                $"The setting {section}:DefaultLocationName must have 1 to LocationNameMaximumLength characters.")
            .ValidateOnStart();
        const string shares = SharesOptions.SectionName;
        services.AddOptions<SharesOptions>()
            .Bind(configuration.GetSection(shares))
            .Validate(options => options.DirectoryQueryMinimumLength >= 1, $"The setting {shares}:DirectoryQueryMinimumLength must be at least 1.")
            .Validate(
                options => options.DirectoryQueryMaximumLength >= options.DirectoryQueryMinimumLength,
                $"The setting {shares}:DirectoryQueryMaximumLength must be at least DirectoryQueryMinimumLength.")
            .Validate(options => options.DirectoryMaximumResults is >= 1 and <= 1000, $"The setting {shares}:DirectoryMaximumResults must be between 1 and 1000.")
            .Validate(options => options.DirectorySearchLimit >= 1, $"The setting {shares}:DirectorySearchLimit must be at least 1.")
            .Validate(options => options.DirectorySearchWindow > TimeSpan.Zero, $"The setting {shares}:DirectorySearchWindow must be greater than zero.")
            .ValidateOnStart();

        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<FilesOptions>>().Value;
            return new FileNameRules(settings.PortableNames, settings.MaximumPathLength, OperatingSystem.IsWindows());
        });
        services.AddScoped<StorageLocationCatalog>();
        services.AddScoped<FileAccessPolicy>();
        services.AddScoped<ShareAccessReader>();
        services.AddScoped<HomePathFollower>();
        services.AddScoped<ShareCatalog>();
        services.AddScoped<FileRequestResolver>();
        services.AddSingleton<FolderArchiveWriter>();
        services.AddScoped<UploadLeftoverCleaner>();
        services.AddScoped<ComposedNamesUpgrade>();
        services.AddSingleton<UploadSlots>();
        services.AddSingleton<SearchSlots>();
        services.AddSingleton<DirectorySearchLimiter>();

        // Registered after the database, so that the migrations have run when it reads the locations. The disks are marked
        // first: the next ones only touch those in place.
        services.AddScoped<StorageLocationMarker>();
        services.AddHostedService<StorageLocationMarkerStartup>();
        services.AddHostedService<UploadLeftoverStartup>();
        services.AddHostedService<ComposedNamesStartup>();
        return services.AddTrash(configuration).AddHomeMoves(configuration).AddQuotas(configuration).AddTextEditor(configuration).AddProtectedFolders(configuration);
    }

    /// <summary>Folders whose files cannot be changed (ADR 0076).</summary>
    private static IServiceCollection AddProtectedFolders(this IServiceCollection services, IConfiguration configuration)
    {
        const string protectedFolders = ProtectedFoldersOptions.SectionName;
        services.AddOptions<ProtectedFoldersOptions>()
            .Bind(configuration.GetSection(protectedFolders))
            .Validate(
                options => options.UnlockDuration >= ProtectedFoldersOptions.ShortestUnlock && options.UnlockDuration <= ProtectedFoldersOptions.LongestUnlock,
                $"The setting {protectedFolders}:UnlockDuration must be between one minute and one day.")
            .Validate(options => options.MaximumPerAccount is >= 1 and <= 1000, $"The setting {protectedFolders}:MaximumPerAccount must be between 1 and 1000.")
            .ValidateOnStart();
        return services.AddScoped<FolderProtection>();
    }

    /// <summary>What the interface's text editor may open (ADR 0044).</summary>
    private static IServiceCollection AddTextEditor(this IServiceCollection services, IConfiguration configuration)
    {
        const string editor = TextEditorOptions.SectionName;
        services.AddOptions<TextEditorOptions>()
            .Bind(configuration.GetSection(editor))
            .Validate(
                options => options.MaximumBytes is >= 1 and <= TextEditorOptions.LargestMaximumBytes,
                $"The setting {editor}:MaximumBytes must be between 1 and {TextEditorOptions.LargestMaximumBytes}.")
            .Validate(
                options => options.Extensions.All(extension => extension.Length > 1 && extension.StartsWith('.') && extension.IndexOfAny(['/', '\\']) < 0),
                $"The setting {editor}:Extensions must list extensions that start with a dot, such as .txt.")
            .ValidateOnStart();
        return services;
    }

    /// <summary>Storage limits per account and the cache of what each one uses (ADR 0021).</summary>
    private static IServiceCollection AddQuotas(this IServiceCollection services, IConfiguration configuration)
    {
        const string quotas = QuotaOptions.SectionName;
        services.AddOptions<QuotaOptions>()
            .Bind(configuration.GetSection(quotas))
            .Validate(
                options => options.DefaultBytes is >= 0 and <= StorageQuotaService.MaximumBytes,
                $"The setting {quotas}:DefaultBytes must be between 0 and {StorageQuotaService.MaximumBytes}, and 0 means no limit.")
            .Validate(options => options.UsageCacheDuration >= TimeSpan.Zero, $"The setting {quotas}:UsageCacheDuration cannot be negative.")
            .ValidateOnStart();
        services.AddSingleton<StorageUsageCache>();
        return services.AddScoped<StorageQuotaService>();
    }

    /// <summary>The trash and its purge (ADR 0019). The worker needs the migrated database.</summary>
    private static IServiceCollection AddTrash(this IServiceCollection services, IConfiguration configuration)
    {
        const string trash = TrashOptions.SectionName;
        services.AddOptions<TrashOptions>()
            .Bind(configuration.GetSection(trash))
            .Validate(options => options.RetentionDays is >= 1 and <= 3650, $"The setting {trash}:RetentionDays must be between 1 and 3650.")
            .Validate(options => options.PurgeInterval >= TrashOptions.MinimumPurgeInterval, $"The setting {trash}:PurgeInterval must be at least one minute.")
            .Validate(options => options.MaximumListedItems is >= 1 and <= 100000, $"The setting {trash}:MaximumListedItems must be between 1 and 100000.")
            .Validate(options => options.PurgeBatchSize is >= 1 and <= 100000, $"The setting {trash}:PurgeBatchSize must be between 1 and 100000.")
            .ValidateOnStart();
        const string search = SearchOptions.SectionName;
        services.AddOptions<SearchOptions>()
            .Bind(configuration.GetSection(search))
            .Validate(options => options.MinimumQueryLength is >= 1 and <= 255, $"The setting {search}:MinimumQueryLength must be between 1 and 255.")
            .Validate(options => options.MaximumQueryLength is >= 1 and <= 255 && options.MaximumQueryLength >= options.MinimumQueryLength, $"The setting {search}:MaximumQueryLength must be between {search}:MinimumQueryLength and 255.")
            .Validate(options => options.MaximumResults is >= 1 and <= 10000, $"The setting {search}:MaximumResults must be between 1 and 10000.")
            .Validate(options => options.MaximumScannedEntries is >= 1 and <= 10000000, $"The setting {search}:MaximumScannedEntries must be between 1 and 10000000.")
            .Validate(options => options.MaximumConcurrentPerUser is >= 1 and <= 100, $"The setting {search}:MaximumConcurrentPerUser must be between 1 and 100.")
            .ValidateOnStart();
        const string versions = VersionsOptions.SectionName;
        services.AddOptions<VersionsOptions>()
            .Bind(configuration.GetSection(versions))
            .Validate(options => options.RetentionDays is >= 1 and <= 3650, $"The setting {versions}:RetentionDays must be between 1 and 3650.")
            .Validate(options => options.MaximumPerFile is >= 1 and <= 1000, $"The setting {versions}:MaximumPerFile must be between 1 and 1000.")
            .ValidateOnStart();
        services.AddScoped<TrashStore>();
        services.AddScoped<FileVersionStore>();
        services.AddSingleton<FileReplaceGate>();
        services.AddSingleton<FileLockStore>();
        services.AddScoped<TrashPurger>();
        return services.AddHostedService<TrashPurgeWorker>();
    }

    /// <summary>Moves of homes between storage locations (ADR 0013). The worker needs the migrated database.</summary>
    private static IServiceCollection AddHomeMoves(this IServiceCollection services, IConfiguration configuration)
    {
        const string moves = HomeMovesOptions.SectionName;
        services.AddOptions<HomeMovesOptions>()
            .Bind(configuration.GetSection(moves))
            .Validate(options => options.CopyBufferBytes is >= 4096 and <= 4194304, $"The setting {moves}:CopyBufferBytes must be between 4096 and 4194304.")
            .Validate(options => options.MaximumPasses >= 1, $"The setting {moves}:MaximumPasses must be at least 1.")
            .Validate(options => options.ProgressSaveInterval > TimeSpan.Zero, $"The setting {moves}:ProgressSaveInterval must be greater than zero.")
            .Validate(options => options.MaximumListedMoves is >= 1 and <= 1000, $"The setting {moves}:MaximumListedMoves must be between 1 and 1000.")
            .ValidateOnStart();
        services.AddSingleton<HomeMoveCopier>();
        services.AddSingleton<IFolderCopier>(provider => provider.GetRequiredService<HomeMoveCopier>());
        services.AddSingleton<HomeMoveQueue>();
        services.AddSingleton<HomeWriteLeases>();
        services.AddScoped<HomeMoveExecutor>();
        services.AddHostedService<HomeMoveWorker>();
        return services;
    }

    private static bool IsStrictlyInside(string? dataDirectory, string folder)
    {
        // A missing data directory is reported by the storage settings, under its own name.
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var root = Path.GetFullPath(dataDirectory);
        var relative = Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(root, folder)));
        return !string.Equals(relative, ".", StringComparison.Ordinal) && !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    public static IEndpointRouteBuilder MapTidholdFiles(this IEndpointRouteBuilder endpoints)
    {
        var files = endpoints.MapGroup("/api/files").RequireAuthorization();
        files.MapGet("/list", FileEndpoints.ListAsync).RequireScope(ApiScopes.FilesRead).Produces<FolderListing>();
        files.MapGet("/search", FileSearchEndpoints.SearchAsync).RequireScope(ApiScopes.FilesRead).Produces<SearchAnswer>();
        files.MapPost("/folders", FileEndpoints.CreateFolderAsync).WithMetadata(new Accounts.RequestBodyLimit(endpoints.ServiceProvider)).RequireScope(ApiScopes.FilesWrite).Produces<FileEntry>(StatusCodes.Status201Created);
        files.MapGet("/content", FileEndpoints.DownloadAsync).RequireScope(ApiScopes.FilesRead);
        files.MapGet("/archive", FileEndpoints.ArchiveAsync).RequireScope(ApiScopes.FilesRead);
        files.MapGet("/editor", (IOptions<TextEditorOptions> editor) => new TextEditorCapabilities(editor.Value.Extensions, editor.Value.MaximumBytes)).CookieOnly();
        files.MapPost("/move", FileOrganizationEndpoints.MoveAsync).WithMetadata(new Accounts.RequestBodyLimit(endpoints.ServiceProvider)).RequireScope(ApiScopes.FilesWrite);
        files.MapDelete(string.Empty, FileOrganizationEndpoints.DeleteAsync).RequireScope(ApiScopes.FilesWrite);
        files.MapPut("/content", FileEndpoints.UploadAsync).WithMetadata(new UploadSizeLimit(endpoints.ServiceProvider)).AddEndpointFilter(ShareUploadActivity.RecordAsync).RequireScope(ApiScopes.FilesWrite);

        endpoints.MapProtectedFolders();
        var bodyLimit = new Accounts.RequestBodyLimit(endpoints.ServiceProvider);
        var shares = endpoints.MapGroup("/api/shares").RequireAuthorization();
        shares.MapGet(string.Empty, ShareEndpoints.OwnedAsync).RequireScope(ApiScopes.SharesRead).Produces<IReadOnlyList<ShareSummary>>();
        shares.MapPost(string.Empty, ShareEndpoints.CreateAsync).WithMetadata(bodyLimit).CookieOnly();
        shares.MapGet("/incoming", ShareEndpoints.IncomingAsync).RequireScope(ApiScopes.SharesRead).Produces<IReadOnlyList<IncomingShare>>();
        shares.MapGet("/{id:guid}", ShareEndpoints.DescribeAsync).RequireScope(ApiScopes.SharesRead).Produces<ShareSummary>();
        shares.MapDelete("/{id:guid}", ShareEndpoints.DeleteAsync).CookieOnly();
        shares.MapPut("/{id:guid}/grants", ShareGrantEndpoints.GrantAsync).WithMetadata(bodyLimit).CookieOnly();
        shares.MapDelete("/{id:guid}/grants/{kind}/{granteeId:guid}", ShareGrantEndpoints.RevokeAsync).CookieOnly();
        endpoints.MapGet("/api/directory/people", DirectoryEndpoints.PeopleAsync).RequireAuthorization().CookieOnly();
        endpoints.MapGet("/api/directory", DirectoryEndpoints.SearchAsync).RequireAuthorization().CookieOnly();
        endpoints.MapGet("/api/account/storage", StorageQuotaEndpoints.GetOwnAsync).RequireAuthorization().CookieOnly();
        endpoints.MapTidholdFileVersions();
        return endpoints.MapTidholdTrash();
    }
}

/// <summary>
/// Raises the largest body Kestrel accepts for uploads to the configured maximum. The setting is read per request, so mapping
/// the routes never reads settings before they are validated.
/// </summary>
internal sealed class UploadSizeLimit(IServiceProvider services) : Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata
{
    public long? MaxRequestBodySize => services.GetRequiredService<IOptions<FilesOptions>>().Value.MaximumUploadBytes;
}
