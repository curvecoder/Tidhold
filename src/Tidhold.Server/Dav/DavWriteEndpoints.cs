using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;
using Tidhold.Server.Sync;

namespace Tidhold.Server.Dav;

/// <summary>
/// WebDAV requests that write one entry: PUT, DELETE and MKCOL. Each goes through the interface's own code (quota, upload
/// slots, trash) and only its answer changes to what WebDAV clients expect.
/// </summary>
internal static class DavWriteEndpoints
{
    public static async Task<IResult> PutAsync(
        HttpContext context,
        string? path,
        FileRequestResolver resolver,
        UploadSlots slots,
        IFreeSpaceReader freeSpace,
        IOptions<FilesOptions> files,
        IOptions<StorageOptions> storage,
        StorageQuotaService quotas,
        FileVersionStore versions,
        HomePathFollower follower,
        FileChangeJournal journal,
        ILoggerFactory loggers)
    {
        var (grant, _, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var existed = File.Exists(grant.FullPath);
        var result = await FileEndpoints.UploadAsync(context, path, overwrite: true, resolver, slots, freeSpace, files, storage, quotas, versions, follower, journal, loggers).ConfigureAwait(false);
        return result switch
        {
            Created<FileEntry> when existed => TypedResults.NoContent(),
            Created<FileEntry> => TypedResults.Created(),

            // WebDAV answers 409 when the folder that should hold the new entry is missing (RFC 4918 9.7.1).
            ProblemHttpResult { StatusCode: StatusCodes.Status404NotFound } => TypedResults.Conflict(),
            _ => result,
        };
    }

    public static async Task<IResult> DeleteAsync(
        HttpContext context,
        string? path,
        FileRequestResolver resolver,
        HomePathFollower follower,
        TrashStore trash,
        UserManager<TidholdUser> users,
        FileVersionStore versions,
        ILoggerFactory loggers)
    {
        // A path that cannot be resolved is left to the delete, which answers why.
        var (grant, relative, _) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return await FileOrganizationEndpoints.DeleteAsync(context, path, resolver, follower, trash, users, loggers).ConfigureAwait(false);
        }

        // Held like a replace, so that a replace cannot slip between the check of the tag and the delete it allows.
        using var held = await versions.HoldAsync(grant.OwnerId, grant.HomePathOf(relative), context.RequestAborted).ConfigureAwait(false);
        if (!WritePreconditions.Of(context.Request).Allow(grant.FullPath))
        {
            return WritePreconditions.Refusal();
        }

        return await FileOrganizationEndpoints.DeleteAsync(context, path, resolver, follower, trash, users, loggers).ConfigureAwait(false);
    }

    public static async Task<IResult> MkcolAsync(HttpContext context, string? path, FileRequestResolver resolver, HomePathFollower follower, FileChangeJournal journal)
    {
        // A body would describe what to create inside the folder, which Tidhold does not support (RFC 4918 9.3).
        if (context.Request.ContentLength > 0)
        {
            return TypedResults.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var result = await FileEndpoints.CreateFolderAsync(context, new FolderRequest(path), resolver, follower, journal).ConfigureAwait(false);
        return result switch
        {
            Created<FileEntry> => TypedResults.Created(),
            ProblemHttpResult { StatusCode: StatusCodes.Status409Conflict } => TypedResults.StatusCode(StatusCodes.Status405MethodNotAllowed),
            ProblemHttpResult { StatusCode: StatusCodes.Status404NotFound } => TypedResults.Conflict(),
            _ => result,
        };
    }
}
