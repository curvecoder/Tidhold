using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Api;
using Tidhold.Server.Data;
using Tidhold.Server.Sync;

namespace Tidhold.Server.Files;

/// <summary>A kept version of a file.</summary>
/// <param name="Id">Identifier used to download, restore or delete it.</param>
/// <param name="Size">Bytes of this content.</param>
/// <param name="ModifiedAt">When this content was last written.</param>
/// <param name="ReplacedBy">User name of who replaced it.</param>
/// <param name="ReplacedAt">When it was replaced.</param>
/// <param name="ExpiresAt">When it is deleted.</param>
internal sealed record FileVersionEntry(Guid Id, long Size, DateTimeOffset ModifiedAt, string ReplacedBy, DateTimeOffset ReplacedAt, DateTimeOffset ExpiresAt);

/// <summary>The versions of a file, newest first.</summary>
/// <param name="Enabled">Whether replacing a file keeps a version.</param>
/// <param name="RetentionDays">Days a version is kept.</param>
/// <param name="Versions">The versions.</param>
internal sealed record FileVersionListing(bool Enabled, int RetentionDays, IReadOnlyList<FileVersionEntry> Versions);

/// <summary>Routes of the versions of a file: list, download, restore and delete (ADR 0028).</summary>
internal static partial class FileVersionEndpoints
{
    private const string LogCategory = "Tidhold.Server.Files.Versions";

    public static IEndpointRouteBuilder MapTidholdFileVersions(this IEndpointRouteBuilder endpoints)
    {
        var versions = endpoints.MapGroup("/api/files/versions").RequireAuthorization();
        versions.MapGet(string.Empty, ListAsync).RequireScope(ApiScopes.FilesRead).Produces<FileVersionListing>();
        versions.MapGet("/{id:guid}/content", DownloadAsync).RequireScope(ApiScopes.FilesRead);
        versions.MapPost("/{id:guid}/restore", RestoreAsync).CookieOnly();
        versions.MapDelete("/{id:guid}", DeleteAsync).CookieOnly();
        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        HttpContext context, string? path, FileRequestResolver resolver, FileVersionStore store, IOptions<VersionsOptions> options)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (!File.Exists(grant.FullPath))
        {
            return FileNotFound();
        }

        var settings = options.Value;
        var versions = await store.ListAsync(grant.OwnerId, grant.HomePathOf(relative), context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(new FileVersionListing(
            settings.Enabled,
            settings.RetentionDays,
            [.. versions.Select(version => new FileVersionEntry(
                version.Id, version.Size, version.ModifiedAt, version.ReplacedBy, version.ReplacedAt, version.ReplacedAt.AddDays(settings.RetentionDays)))]));
    }

    private static async Task<IResult> DownloadAsync(HttpContext context, Guid id, string? path, FileRequestResolver resolver, FileVersionStore store)
    {
        var (version, grant, relative, refusal) = await FindAsync(context, id, path, SpaceAccess.Read, resolver, store).ConfigureAwait(false);
        if (version is null || grant is null)
        {
            return refusal ?? VersionNotFound();
        }

        string? content;
        try
        {
            content = await store.ContentPathAsync(version, context.RequestAborted).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // A link planted on the way to the trash folder: the version is not served through it, as if it were missing.
            return VersionNotFound();
        }

        if (content is null || !File.Exists(content))
        {
            return VersionNotFound();
        }

        // Served like the file itself: an attachment of an opaque type, never run in the application's origin.
        context.Response.Headers.CacheControl = "private, no-cache";
        return TypedResults.PhysicalFile(
            content,
            "application/octet-stream",
            fileDownloadName: relative.Name,
            lastModified: version.ModifiedAt,
            enableRangeProcessing: true);
    }

    private static async Task<IResult> RestoreAsync(
        HttpContext context,
        Guid id,
        string? path,
        FileRequestResolver resolver,
        FileVersionStore store,
        HomePathFollower follower,
        UserManager<TidholdUser> users,
        FileChangeJournal journal,
        ILoggerFactory loggers)
    {
        var (asked, askedRelative, failed) = await resolver.ResolveAsync(context, path, SpaceAccess.Write).ConfigureAwait(false);
        if (asked is null)
        {
            return failed ?? TypedResults.NotFound();
        }

        // Found again under the hold: while this waited, the file may have been moved or deleted, and restoring would create one.
        using var held = await follower.HoldAsync(asked.OwnerId, asked.HomePathOf(askedRelative), context.RequestAborted).ConfigureAwait(false);
        var (version, grant, relative, refusal) = await FindAsync(context, id, path, SpaceAccess.Write, resolver, store).ConfigureAwait(false);
        if (version is null || grant is null)
        {
            return refusal ?? VersionNotFound();
        }

        if (await resolver.RefuseIfProtectedAsync(context, grant, relative).ConfigureAwait(false) is { } isProtected)
        {
            return isProtected;
        }

        try
        {
            var failure = await store.RestoreAsync(version, grant, grant.HomePathOf(relative), users.GetUserName(context.User) ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
            await journal.RecordAsync(grant.OwnerId, grant.HomePathOf(relative)).ConfigureAwait(false);
            return failure switch
            {
                null => TypedResults.NoContent(),
                VersionRestoreFailure.LocationUnavailable => TypedResults.Problem(
                    "The disk that holds this version cannot be reached. Ask the administrator.", statusCode: StatusCodes.Status503ServiceUnavailable, title: "The version cannot be reached."),
                VersionRestoreFailure.NoRoomForCurrent => TypedResults.Problem(
                    "The current content must be kept as a version first, and it does not fit in the storage quota.", statusCode: StatusCodes.Status507InsufficientStorage, title: "Not enough space."),
                _ => VersionNotFound(),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file held open or a permission the server lacks: the file and its versions are as they were. Noted all the
            // same, in case the current content could not go back in place.
            await journal.RecordAsync(grant.OwnerId, grant.HomePathOf(relative)).ConfigureAwait(false);
            LogRestoreFailed(loggers.CreateLogger(LogCategory), exception, version.Id);
            return TypedResults.Problem("The file is in use or the server may not write it. Try again in a moment.", statusCode: StatusCodes.Status409Conflict, title: "The version could not be restored.");
        }
    }

    private static async Task<IResult> DeleteAsync(
        HttpContext context, Guid id, string? path, FileRequestResolver resolver, FileVersionStore store, HomePathFollower follower, ILoggerFactory loggers)
    {
        var (asked, _, failed) = await resolver.ResolveAsync(context, path, SpaceAccess.Write).ConfigureAwait(false);
        if (asked is null)
        {
            return failed ?? TypedResults.NotFound();
        }

        // Held, so that the file does not enter a protected folder, nor its folder become one, between the check and the deletion.
        using var held = await follower.HoldAsync(asked.OwnerId, context.RequestAborted).ConfigureAwait(false);
        var (version, grant, relative, refusal) = await FindAsync(context, id, path, SpaceAccess.Write, resolver, store).ConfigureAwait(false);
        if (version is null || grant is null)
        {
            return refusal ?? VersionNotFound();
        }

        if (await resolver.RefuseIfProtectedAsync(context, grant, relative).ConfigureAwait(false) is { } isProtected)
        {
            return isProtected;
        }

        try
        {
            return await store.DeleteAsync(version, context.RequestAborted).ConfigureAwait(false)
                ? TypedResults.NoContent()
                : TypedResults.Problem("The disk that holds this version cannot be reached. Ask the administrator.", statusCode: StatusCodes.Status503ServiceUnavailable, title: "The version cannot be reached.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The content could not be deleted: the version stays listed and can be deleted again.
            LogDeleteFailed(loggers.CreateLogger(LogCategory), exception, version.Id);
            return TypedResults.Problem("The server could not delete this version. Try again in a moment.", statusCode: StatusCodes.Status409Conflict, title: "The version could not be deleted.");
        }
    }

    // A version is found only through the file it belongs to, with the access the file gives: its id alone opens nothing.
    private static async Task<(FileVersion? Version, FileAccessGrant? Grant, RelativePath Relative, IResult? Refusal)> FindAsync(
        HttpContext context, Guid id, string? path, SpaceAccess access, FileRequestResolver resolver, FileVersionStore store)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, access).ConfigureAwait(false);
        if (grant is null)
        {
            return (null, null, relative, failure ?? TypedResults.NotFound());
        }

        // Versions belong to a file that exists: a deleted file's versions are gone with it.
        if (!File.Exists(grant.FullPath))
        {
            return (null, null, relative, VersionNotFound());
        }

        var version = await store.FindAsync(grant.OwnerId, grant.HomePathOf(relative), id, context.RequestAborted).ConfigureAwait(false);
        return (version, grant, relative, null);
    }

    private static IResult FileNotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This file does not exist.");

    private static IResult VersionNotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This version does not exist.");

    [LoggerMessage(Level = LogLevel.Warning, Message = "Version {Id} could not be restored.")]
    private static partial void LogRestoreFailed(ILogger logger, Exception exception, Guid id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Version {Id} could not be deleted.")]
    private static partial void LogDeleteFailed(ILogger logger, Exception exception, Guid id);
}
