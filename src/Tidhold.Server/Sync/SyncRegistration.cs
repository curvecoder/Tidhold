using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;
using Tidhold.Server.Dav;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>Folder synchronisation: the journal of changes, always kept, and the routes that read it.</summary>
internal static class SyncRegistration
{
    public static IServiceCollection AddTidholdSync(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = SyncOptions.SectionName;
        services.AddOptions<SyncOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.JournalRetentionDays is >= 1 and <= 3650, $"The setting {section}:JournalRetentionDays must be between 1 and 3650.")
            .Validate(options => options.EntriesReadAtOnce is >= 1 and <= 100000, $"The setting {section}:EntriesReadAtOnce must be between 1 and 100000.")
            .Validate(options => options.MaximumChangesPerAnswer is >= 1 and <= 100000, $"The setting {section}:MaximumChangesPerAnswer must be between 1 and 100000.")
            .Validate(options => options.MaximumJournalLines is >= 100 and <= 10000000, $"The setting {section}:MaximumJournalLines must be between 100 and 10000000.")
            .Validate(options => options.MaximumConcurrentListings is >= 1 and <= 100, $"The setting {section}:MaximumConcurrentListings must be between 1 and 100.")
            .Validate(options => options.MaximumStreamsPerAccount is >= 1 and <= 1000, $"The setting {section}:MaximumStreamsPerAccount must be between 1 and 1000.")
            .Validate(options => options.KeepAliveInterval >= SyncOptions.MinimumKeepAliveInterval, $"The setting {section}:KeepAliveInterval must be at least one second.")
            .Validate(options => options.StreamLifetime >= options.KeepAliveInterval, $"The setting {section}:StreamLifetime cannot be shorter than {section}:KeepAliveInterval.")
            .Validate(options => options.MaximumPartBytes is >= 65536 and <= 1073741824, $"The setting {section}:MaximumPartBytes must be between 65536 and 1073741824.")
            .Validate(options => options.MaximumPendingUploads is >= 1 and <= 10000, $"The setting {section}:MaximumPendingUploads must be between 1 and 10000.")
            .Validate(options => options.MaximumChoicesPerAccount is >= 1 and <= 10000, $"The setting {section}:MaximumChoicesPerAccount must be between 1 and 10000.")
            .Validate(options => options.MaximumChoicesBytes is >= 1024 and <= 16777216, $"The setting {section}:MaximumChoicesBytes must be between 1024 and 16777216.")
            .Validate(options => options.MaximumComputersPerAccount is >= 1 and <= 1000, $"The setting {section}:MaximumComputersPerAccount must be between 1 and 1000.")
            .Validate(options => options.MaximumComputerBytes is >= 1024 and <= 16777216, $"The setting {section}:MaximumComputerBytes must be between 1024 and 16777216.")
            .Validate(options => options.ChoicesRetentionDays is >= 1 and <= 3650, $"The setting {section}:ChoicesRetentionDays must be between 1 and 3650.")
            .Validate(options => options.PendingUploadLifetime >= SyncOptions.MinimumPendingUploadLifetime, $"The setting {section}:PendingUploadLifetime must be at least one hour.")
            .ValidateOnStart();
        services.AddSingleton<SyncSignals>();
        services.AddSingleton<SyncListingSlots>();
        services.AddSingleton<PartialUploadGate>();
        services.AddScoped<PartialUploadStore>();
        services.AddScoped<SyncEntryReader>();
        return services.AddScoped<FileChangeJournal>();
    }

    /// <summary>
    /// Maps the routes in a group that signs in with an app password and keeps it in its folder. Switched off, nothing is
    /// served, but the journal is still written: switched on again, clients miss nothing.
    /// </summary>
    public static void MapSyncRoutes(this RouteGroupBuilder group, IServiceProvider services)
    {
        if (!services.GetRequiredService<IOptions<SyncOptions>>().Value.Enabled)
        {
            return;
        }

        group.AddEndpointFilter(OpenOwnFilesAsync);
        group.AddEndpointFilter(MarkDisksAsync);
        MapReading(group, services);

        // An app password limited to one folder sees no share, as on a network drive (ADR 0044).
        group.MapGet("/shares", SyncShareEndpoints.ListAsync).AddEndpointFilter(DavFolderLimit.RefuseSharesAsync);
        MapReading(group.MapGroup(SyncShareEndpoints.Route).AddEndpointFilter(DavFolderLimit.RefuseSharesAsync).AddEndpointFilter(SyncShareEndpoints.OpenAsync), services);

        // They name folders a limited app password must not know.
        var computers = group.MapGroup("/computers").AddEndpointFilter(DavFolderLimit.RefuseSharesAsync);
        computers.MapGet(string.Empty, SyncComputerEndpoints.ListAsync);
        computers.MapPut("/{id:guid}", SyncComputerEndpoints.WriteAsync).WithMetadata(new JsonSizeLimit(services, options => options.MaximumComputerBytes));
        computers.MapDelete("/{id:guid}", SyncComputerEndpoints.ForgetAsync);

        // For the account's own files only: unfinished uploads count against the owner, whose places a guest could use up.
        group.MapPost("/uploads", PartialUploadEndpoints.BeginAsync);
        group.MapGet("/uploads/{id:guid}", PartialUploadEndpoints.StateAsync);
        group.MapPut("/uploads/{id:guid}", PartialUploadEndpoints.PartAsync).WithMetadata(new PartSizeLimit(services));
        group.MapPost("/uploads/{id:guid}/publish", PartialUploadEndpoints.PublishAsync);
        group.MapDelete("/uploads/{id:guid}", PartialUploadEndpoints.GiveUpAsync);
    }

    private static void MapReading(RouteGroupBuilder group, IServiceProvider services)
    {
        group.MapGet("/space", SyncEndpoints.SpaceAsync);
        group.MapGet("/tree", SyncEndpoints.TreeAsync);
        group.MapGet("/changes", SyncEndpoints.ChangesAsync);
        group.MapGet("/entry", SyncEndpoints.EntryAsync);
        group.MapGet("/digests", SyncEndpoints.DigestsAsync);
        group.MapGet("/events", SyncEventEndpoints.StreamAsync);

        // Also for who may only read a share: it writes what this account leaves out of it, and changes none of its files.
        group.MapGet("/choices", SyncChoicesEndpoints.ListAsync);
        group.MapPut("/choices/{id:guid}", SyncChoicesEndpoints.WriteAsync).WithMetadata(new JsonSizeLimit(services, options => options.MaximumChoicesBytes));
        group.MapDelete("/choices/{id:guid}", SyncChoicesEndpoints.ForgetAsync);
    }

    // The files of others have their own routes: a share named in the query is not opened.
    private static ValueTask<object?> OpenOwnFilesAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        if (DavFolderLimit.FolderOf(invocation.HttpContext) is null)
        {
            FileRequestResolver.UseSpace(invocation.HttpContext, FileSpace.Home);
        }

        return next(invocation);
    }

    // A disk that held no file at the last start could not be marked then. A client that keeps a copy of it needs the marker.
    private static async ValueTask<object?> MarkDisksAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        await context.RequestServices.GetRequiredService<StorageLocationMarker>().MarkKnownDisksAsync(atStart: false, context.RequestAborted).ConfigureAwait(false);
        return await next(invocation).ConfigureAwait(false);
    }

    /// <summary>Lets a part be as large as the setting allows, rather than as large as an ordinary request.</summary>
    private sealed class PartSizeLimit(IServiceProvider services) : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => services.GetRequiredService<IOptions<SyncOptions>>().Value.MaximumPartBytes;
    }

    /// <summary>Refuses a text that is far too long before it is read. JSON may write a letter with six.</summary>
    private sealed class JsonSizeLimit(IServiceProvider services, Func<SyncOptions, int> read) : IRequestSizeLimitMetadata
    {
        private const int LongestEscape = 6;

        public long? MaxRequestBodySize => (long)read(services.GetRequiredService<IOptions<SyncOptions>>().Value) * LongestEscape;
    }
}
