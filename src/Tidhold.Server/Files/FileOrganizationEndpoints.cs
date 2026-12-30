using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Moving, renaming and deleting files and folders in the signed-in user's home.</summary>
internal static class FileOrganizationEndpoints
{
    // Category of the log lines. A static class cannot be the type argument of ILogger<T>.
    private const string LogCategory = "Tidhold.Server.Files.FileOrganization";

    public static async Task<IResult> MoveAsync(HttpContext context, MoveRequest request, FileRequestResolver resolver, HomePathFollower follower, ILoggerFactory loggers)
    {
        var (target, targetPath, failure) = await resolver.ResolveAsync(context, request.To, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (target is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        using var held = await follower.HoldAsync(target.OwnerId, target.HomePathOf(targetPath), context.RequestAborted).ConfigureAwait(false);
        return await MoveHeldAsync(context, request, resolver, follower, loggers).ConfigureAwait(false);
    }

    /// <summary>
    /// The move itself, for a caller that holds the home. The paths are resolved here, under the hold: while the request waited,
    /// the folder of a share may have moved and left its place to another one.
    /// </summary>
    public static async Task<IResult> MoveHeldAsync(HttpContext context, MoveRequest request, FileRequestResolver resolver, HomePathFollower follower, ILoggerFactory loggers)
    {
        // Both paths resolve in the space the request names, so a move never hands data to another owner (ADR 0009).
        var (source, sourcePath, sourceFailure) = await resolver.ResolveAsync(context, request.From, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (source is null)
        {
            return sourceFailure ?? TypedResults.NotFound();
        }

        var (target, targetPath, targetFailure) = await resolver.ResolveAsync(context, request.To, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (target is null)
        {
            return targetFailure ?? TypedResults.NotFound();
        }

        if (source.OnlyEntry is not null)
        {
            return SharedAlone();
        }

        if (sourcePath.IsRoot || targetPath.IsRoot)
        {
            return Conflict("The top folder of this space cannot be moved or replaced.");
        }

        var isFolder = Directory.Exists(source.FullPath);
        if (!isFolder && !File.Exists(source.FullPath))
        {
            return NotFound("This file or folder does not exist.");
        }

        var refusal = await resolver.RefuseIfProtectedAsync(context, source, sourcePath).ConfigureAwait(false) ?? CheckTarget(source.FullPath, target.FullPath, isFolder);
        if (refusal is not null)
        {
            return refusal;
        }

        // Shares and links still naming the free target path belong to an entry that is gone. The moved entry must not inherit them.
        // A rename that only changes case on a file system that ignores it names the entry itself there, which keeps its own.
        if (!IsSameEntry(source.FullPath, target.FullPath))
        {
            await follower.ForgetAsync(target.OwnerId, target.HomePathOf(targetPath), context.RequestAborted).ConfigureAwait(false);
        }

        var failure = MoveOnDisk(source.FullPath, target.FullPath, isFolder, loggers.CreateLogger(LogCategory));
        if (failure is not null)
        {
            return failure;
        }

        // The disk has changed already: shares and links must follow even when the client has left, or they would point nowhere.
        await follower.FollowMoveAsync(source.OwnerId, source.HomePathOf(sourcePath), target.HomePathOf(targetPath), CancellationToken.None).ConfigureAwait(false);

        FileSystemInfo moved = isFolder ? new DirectoryInfo(target.FullPath) : new FileInfo(target.FullPath);
        return TypedResults.Ok(FileEntry.Of(moved));
    }

    public static async Task<IResult> DeleteAsync(
        HttpContext context, string? path, FileRequestResolver resolver, HomePathFollower follower, TrashStore trash, UserManager<TidholdUser> users, ILoggerFactory loggers)
    {
        var (grant, _, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        using var held = await follower.HoldAsync(grant.OwnerId, context.RequestAborted).ConfigureAwait(false);
        return await DeleteHeldAsync(context, path, resolver, follower, trash, users, loggers).ConfigureAwait(false);
    }

    /// <summary>The delete itself, for a caller that holds the home. The path is resolved under the hold, as for a move.</summary>
    public static async Task<IResult> DeleteHeldAsync(
        HttpContext context, string? path, FileRequestResolver resolver, HomePathFollower follower, TrashStore trash, UserManager<TidholdUser> users, ILoggerFactory loggers)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (grant.OnlyEntry is not null)
        {
            return SharedAlone();
        }

        if (relative.IsRoot)
        {
            return Conflict("The top folder of this space cannot be deleted.");
        }

        if (!Exists(grant.FullPath))
        {
            return NotFound("This file or folder does not exist.");
        }

        if (await resolver.RefuseIfProtectedAsync(context, grant, relative).ConfigureAwait(false) is { } isProtected)
        {
            return isProtected;
        }

        try
        {
            // Goes to the owner's trash, also when a user of a share deletes it (ADR 0019).
            await trash.MoveToTrashAsync(grant, grant.HomePathOf(relative), users.GetUserName(context.User) ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The move to the trash is one rename, so nothing was deleted.
            loggers.CreateLogger(LogCategory).LogWarning(exception, "Moving {Path} to the trash failed", relative);
            return Conflict("The file system refused the delete. Nothing was deleted. A file may be open in another program.");
        }

        // After the move, so that a refused delete keeps its shares and links. A restore does not bring them back (ADR 0019).
        // The entry is in the trash already: they are forgotten even when the client has left, or the next entry of that name
        // would inherit them.
        await follower.ForgetAsync(grant.OwnerId, grant.HomePathOf(relative), CancellationToken.None, ShareEndpoints.CallerOf(context, users)).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static IResult? MoveOnDisk(string source, string target, bool isFolder, ILogger logger)
    {
        try
        {
            if (isFolder)
            {
                Directory.Move(source, target);
            }
            else
            {
                File.Move(source, target, overwrite: false);
            }

            return null;
        }
        catch (IOException) when (Exists(target) && Exists(source))
        {
            // Another request took the name between the check and the move. Nothing was moved.
            return Conflict("A file or folder with this name was created meanwhile.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file held open or a permission the server lacks. A move is one rename, so nothing was moved.
            logger.LogWarning(exception, "Moving {Source} to {Target} failed", source, target);
            return Conflict("The file system refused the move. A file may be open in another program. Try again later.");
        }
    }

    private static IResult? CheckTarget(string source, string target, bool isFolder)
    {
        if (!Directory.Exists(Path.GetDirectoryName(target)))
        {
            return NotFound("The destination folder does not exist.");
        }

        if (isFolder && target.StartsWith(source + Path.DirectorySeparatorChar, PathComparison))
        {
            return Conflict("A folder cannot be moved into itself.");
        }

        return Exists(target) && !IsSameEntry(source, target) ? Conflict("A file or folder with this name exists already.") : null;
    }

    // Windows file systems ignore case: there "Photos" and "PHOTOS" are one folder, and "report.txt" to "Report.txt" is a rename.
    internal static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool IsSameEntry(string source, string target) =>
        OperatingSystem.IsWindows() && string.Equals(source, target, StringComparison.OrdinalIgnoreCase);

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    // The file is all there is to a share of one file, as the top folder is to the share of a folder (ADR 0066).
    private static IResult SharedAlone() => TypedResults.Problem(
        "This file was shared on its own. Only its owner can rename, move or delete it.",
        statusCode: StatusCodes.Status403Forbidden,
        title: "This change is not allowed.");

    private static IResult NotFound(string title) => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: title);

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: "This change cannot be made.");
}
