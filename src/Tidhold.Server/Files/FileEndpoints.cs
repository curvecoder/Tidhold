using System.Buffers;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;
using Tidhold.Server.Sync;

namespace Tidhold.Server.Files;

/// <summary>Listing, folders, upload and download in the signed-in user's home (ADR 0008).</summary>
internal static partial class FileEndpoints
{
    private const long BytesPerMegabyte = 1024 * 1024;
    internal const string UploadsFolder = ".uploads";
    internal const string PartialFileExtension = ".part";

    public static async Task<IResult> ListAsync(HttpContext context, string? path, FileRequestResolver resolver, FolderProtection protection, FileNameRules rules, IOptions<FilesOptions> files)
    {
        var (grant, relative, failure) = await resolver.ResolveListedAsync(context, path).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (!Directory.Exists(grant.FullPath))
        {
            return FolderNotFound();
        }

        var isProtected = await protection.HoldsAsync(grant.OwnerId, grant.HomePathOf(relative), context.RequestAborted).ConfigureAwait(false);
        var (entries, truncated) = FolderEntryReader.Read(grant, relative, rules, files.Value.MaximumListingEntries);
        return TypedResults.Ok(new FolderListing(relative.Value, entries, truncated, ShareRightText.Of(grant.Access), grant.OnlyEntry is not null, isProtected));
    }

    public static async Task<IResult> CreateFolderAsync(HttpContext context, FolderRequest request, FileRequestResolver resolver, HomePathFollower follower, FileChangeJournal journal)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, request.Path, SpaceAccess.Write).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        using var held = await follower.HoldAsync(grant.OwnerId, grant.HomePathOf(relative), context.RequestAborted).ConfigureAwait(false);
        if (request.KeepExisting && !relative.IsRoot && Directory.Exists(grant.FullPath))
        {
            return TypedResults.Ok(FileEntry.Of(new DirectoryInfo(grant.FullPath)));
        }

        if (relative.IsRoot || Directory.Exists(grant.FullPath) || File.Exists(grant.FullPath))
        {
            return Conflict("A file or folder with this name exists already.");
        }

        if (!Directory.Exists(Path.GetDirectoryName(grant.FullPath)))
        {
            return FolderNotFound();
        }

        // A share still naming this path belongs to a folder that is gone. The new folder must not inherit its grants.
        await follower.ForgetAsync(grant.OwnerId, grant.HomePathOf(relative), context.RequestAborted).ConfigureAwait(false);
        DirectoryInfo created;
        try
        {
            created = Directory.CreateDirectory(grant.FullPath);
        }
        catch (IOException) when (File.Exists(grant.FullPath))
        {
            // An upload took the name between the checks and the creation. This request is refused like a taken name.
            return Conflict("A file or folder with this name exists already.");
        }

        await journal.RecordAsync(grant.OwnerId, grant.HomePathOf(relative)).ConfigureAwait(false);
        return TypedResults.Created($"/api/files/list?path={Uri.EscapeDataString(relative.Value)}", FileEntry.Of(created));
    }

    public static async Task<IResult> DownloadAsync(HttpContext context, string? path, FileRequestResolver resolver)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var file = new FileInfo(grant.FullPath);
        if (!file.Exists)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This file does not exist.");
        }

        // Always an attachment of an opaque type: a stored HTML or SVG file must never run in the application's origin.
        // No proxy may recompress or rewrite it: the tag names these exact bytes, which a conditional save compares (ADR 0044).
        context.Response.Headers.CacheControl = "private, no-cache, no-transform";
        return TypedResults.PhysicalFile(
            file.FullName,
            "application/octet-stream",
            fileDownloadName: relative.Name,
            lastModified: new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
            entityTag: FileEntityTag.Of(file),
            enableRangeProcessing: true);
    }

    public static async Task<IResult> ArchiveAsync(HttpContext context, string? path, FileRequestResolver resolver, FolderArchiveWriter writer, IOptions<FilesOptions> files)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var folder = new DirectoryInfo(grant.FullPath);
        if (!folder.Exists)
        {
            return FolderNotFound();
        }

        context.Response.Headers.CacheControl = "private, no-cache";
        return writer.Archive(folder, relative, ArchiveName(context, folder, relative, files.Value), context.RequestAborted);
    }

    /// <summary>
    /// The root of a home is a folder named after an internal identifier, so its archive takes the name from the settings.
    /// The root of a share and any subfolder have their real name.
    /// </summary>
    private static string ArchiveName(HttpContext context, DirectoryInfo folder, RelativePath relative, FilesOptions files)
    {
        if (!relative.IsRoot)
        {
            return relative.Name;
        }

        return context.Request.Query.ContainsKey("share") ? folder.Name : files.HomeArchiveName;
    }

    public static async Task<IResult> UploadAsync(
        HttpContext context,
        string? path,
        bool? overwrite,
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
        if (!OriginalDate.TryRead(context.Request, out var originalDate))
        {
            return OriginalDate.Refusal();
        }

        var (grant, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Write).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        using var slot = slots.TryTake(grant.UserId, files.Value.MaximumConcurrentUploadsPerUser);
        if (slot is null)
        {
            return TooManyUploads(files.Value.MaximumConcurrentUploadsPerUser);
        }

        var preconditions = WritePreconditions.Of(context.Request);
        var refusal = CheckTarget(grant, relative, overwrite == true, preconditions)
            ?? await RefuseReplaceAsync(context, resolver, grant, relative).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        // A replaced file frees its own length, so only the difference counts against the quota of the space's owner.
        var replaced = overwrite == true && File.Exists(grant.FullPath) ? new FileInfo(grant.FullPath).Length : 0;
        // Checked before the quota, whose first read of an account walks its home.
        if (context.Request.ContentLength > files.Value.MaximumUploadBytes)
        {
            return TooLarge(files.Value.MaximumUploadBytes);
        }

        // A body without length reserves nothing: it is held to what is left when it starts, and other uploads running meanwhile
        // can still use the same room (ADR 0021).
        using var reservation = await quotas.ReserveAsync(grant.OwnerId, (context.Request.ContentLength ?? 0) - replaced, context.RequestAborted).ConfigureAwait(false);
        var quotaBytes = reservation.RemainingBytes == long.MaxValue ? long.MaxValue : reservation.RemainingBytes + replaced;
        var space = new UploadSpace(freeSpace, grant.LocationRootPath, storage.Value.MinimumFreeSpaceMegabytes * BytesPerMegabyte, quotaBytes);
        refusal = CheckSize(context.Request.ContentLength, files.Value, space);
        if (refusal is not null)
        {
            return refusal;
        }

        var target = new UploadTarget(grant, relative, overwrite == true, versions, preconditions, new UploadFollowers(follower, journal, resolver), reservation);
        var result = await ReceiveAsync(context, target, files.Value, space, quotas, loggers).ConfigureAwait(false);
        await CompleteAsync(context, target, result, originalDate).ConfigureAwait(false);
        return result;
    }

    /// <summary>Puts a file that already waits whole on the disk of the home at its place, as the end of an upload does.</summary>
    internal static async Task<IResult> PublishAsync(
        HttpContext context, string staged, UploadTarget target, DateTimeOffset? originalDate, StorageQuotaService quotas, ILoggerFactory loggers)
    {
        var result = await PublishVersionedAsync(context, staged, target, quotas, loggers.CreateLogger(typeof(FileEndpoints))).ConfigureAwait(false);
        await CompleteAsync(context, target, result, originalDate).ConfigureAwait(false);
        return result;
    }

    // What follows a file that took its place: its new tag and the journal of changes.
    private static async Task CompleteAsync(
        HttpContext context, UploadTarget target, IResult result, DateTimeOffset? originalDate)
    {
        var (grant, relative) = (target.Grant, target.Relative);
        if (result is Created<FileEntry> { Value: { } entry })
        {
            // The new tag lets the client save again without reading the file back first.
            context.Response.Headers.ETag = FileEntityTag.TextOf(entry.ModifiedAt, entry.Size);
            context.Response.Headers.CacheControl = "no-store, no-transform";

            await target.Followers.Journal.RecordUploadAsync(grant.OwnerId, grant.HomePathOf(relative), FileEntityTag.TextOf(entry.ModifiedAt, entry.Size), originalDate).ConfigureAwait(false);
        }
    }

    private static async Task<IResult> ReceiveAsync(
        HttpContext context,
        UploadTarget target,
        FilesOptions files,
        UploadSpace space,
        StorageQuotaService quotas,
        ILoggerFactory loggers)
    {
        var uploads = Directory.CreateDirectory(Path.Combine(target.Grant.LocationRootPath, UploadsFolder)).FullName;
        var staged = Path.Combine(uploads, $"{Guid.NewGuid():N}{PartialFileExtension}");
        try
        {
            return await CopyBodyAsync(context.Request.Body, staged, files, space, context.RequestAborted).ConfigureAwait(false) switch
            {
                CopyOutcome.TooLarge => TooLarge(files.MaximumUploadBytes),
                CopyOutcome.DiskFull => DiskFull(),
                CopyOutcome.QuotaUsedUp => QuotaUsedUp(),
                CopyOutcome.Interrupted => Interrupted(),
                _ => await PublishVersionedAsync(context, staged, target, quotas, loggers.CreateLogger(typeof(FileEndpoints))).ConfigureAwait(false),
            };
        }
        finally
        {
            // Gone already once published. Otherwise the partial file of a refused, failed or aborted upload goes now.
            DeleteStaged(staged, loggers.CreateLogger(typeof(FileEndpoints)));
        }
    }

    /// <summary>Deletes the partial file of an upload. A file held open is left, or its error would hide the answer of the upload.</summary>
    internal static void DeleteStaged(string staged, ILogger logger)
    {
        try
        {
            File.Delete(staged);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogStagedLeft(logger, exception, staged);
        }
    }

    internal static ProblemHttpResult TooManyUploads(int maximumConcurrentUploadsPerUser) => TypedResults.Problem(
        $"You already send {maximumConcurrentUploadsPerUser} files. Wait for one to finish.",
        statusCode: StatusCodes.Status429TooManyRequests,
        title: "Too many uploads at once.");

    internal static IResult? CheckTarget(FileAccessGrant grant, RelativePath relative, bool overwrite, WritePreconditions preconditions)
    {
        if (relative.IsRoot || Directory.Exists(grant.FullPath))
        {
            return Conflict("A folder has this name.");
        }

        if (!Directory.Exists(Path.GetDirectoryName(grant.FullPath)))
        {
            return FolderNotFound();
        }

        // Checked before the body is read, so that a stale save fails at once, and again just before the file is replaced.
        if (!preconditions.Allow(grant.FullPath))
        {
            return WritePreconditions.Refusal();
        }

        return !overwrite && File.Exists(grant.FullPath) ? Conflict("A file with this name exists already.") : null;
    }

    /// <summary>The answer that refuses to replace a file of a protected folder. A file that takes a free name is accepted.</summary>
    internal static async Task<IResult?> RefuseReplaceAsync(HttpContext context, FileRequestResolver resolver, FileAccessGrant grant, RelativePath relative) =>
        File.Exists(grant.FullPath) ? await resolver.RefuseIfProtectedAsync(context, grant, relative).ConfigureAwait(false) : null;

    internal static IResult? CheckSize(long? length, FilesOptions files, UploadSpace space)
    {
        if (length > files.MaximumUploadBytes)
        {
            return TooLarge(files.MaximumUploadBytes);
        }

        if (length > space.QuotaBytes)
        {
            return QuotaUsedUp();
        }

        return space.Allows(length ?? 0) ? null : DiskFull();
    }

    // The free space is read again while the body arrives: a body without length, or several uploads at once, would
    // otherwise pass the first check and fill the disk the database lives on.
    internal static async Task<CopyOutcome> CopyBodyAsync(Stream body, string staged, FilesOptions files, UploadSpace space, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(files.TransferBufferBytes);
        var target = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);
        await using (target.ConfigureAwait(false))
        {
            var writer = new StagedFileWriter(target, files.FlushToDiskBytes);
            try
            {
                long total = 0;
                var nextCheck = files.FreeSpaceCheckBytes;
                int read;
                while ((read = await ReadBodyAsync(body, buffer.AsMemory(0, files.TransferBufferBytes), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > files.MaximumUploadBytes)
                    {
                        return CopyOutcome.TooLarge;
                    }

                    // A body sent without a length is counted while it arrives.
                    if (total > space.QuotaBytes)
                    {
                        return CopyOutcome.QuotaUsedUp;
                    }

                    if (total >= nextCheck)
                    {
                        nextCheck = total + files.FreeSpaceCheckBytes;
                        if (!space.Allows(read))
                        {
                            return CopyOutcome.DiskFull;
                        }
                    }

                    await writer.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }

                if (read != 0)
                {
                    return CopyOutcome.Interrupted;
                }

                await writer.CompleteAsync(cancellationToken).ConfigureAwait(false);
                return CopyOutcome.Complete;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    /// <summary>Copies one part of a file, hashed on the way. Returns its length, or -1 when it stopped before its end.</summary>
    internal static async Task<long> CopyPartAsync(Stream body, StagedFileWriter writer, IncrementalHash hash, int bufferBytes, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(bufferBytes);
        try
        {
            long total = 0;
            int read;
            while ((read = await ReadBodyAsync(body, buffer.AsMemory(0, bufferBytes), cancellationToken).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await writer.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                total += read;
            }

            return read == 0 ? total : -1;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // A phone that loses its network in the middle of an upload ends the body early. Kestrel reports it by an exception that,
    // left to the error handler, was logged as a server error and counted towards the administrator's error alert.
    // -1 tells the copy that the body stopped before its end.
    private static async Task<int> ReadBodyAsync(Stream body, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status400BadRequest)
        {
            return -1;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The replace of {Path} failed and its previous content could not be put back. It stays as a version.")]
    private static partial void LogReturnFailed(ILogger logger, Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The partial file of an upload could not be deleted: {Path}. The next start removes it.")]
    private static partial void LogStagedLeft(ILogger logger, Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An upload could not replace {Path}: the file is in use or the server may not write it.")]
    private static partial void LogReplaceRefused(ILogger logger, Exception exception, string path);

    // The file being replaced becomes a version first. If the new content then cannot take its place, the version goes back.
    private static async Task<IResult> PublishVersionedAsync(
        HttpContext context, string staged, UploadTarget target, StorageQuotaService quotas, ILogger logger)
    {
        var (grant, relative, overwrite, versions, preconditions, followers, room) = target;
        var homePath = grant.HomePathOf(relative);
        // On a disk without hard links, a replace leaves the name free for a moment: nothing may take it then, nor may the folder
        // move or go between the last checks and the arrival of the file.
        using var held = await followers.Paths.HoldAsync(grant.OwnerId, homePath, context.RequestAborted).ConfigureAwait(false);

        // Another save may have replaced the file while this body arrived. Under the hold, no other replace can come in between.
        if (!preconditions.IsEmpty && !preconditions.Allow(grant.FullPath))
        {
            return WritePreconditions.Refusal();
        }

        if (await RefuseNowAsync(context, target, homePath).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        // The file it replaces, or the usage, may have changed too. What counts is what this replace frees now.
        var size = new FileInfo(staged).Length;
        var replaced = overwrite && new FileInfo(grant.FullPath) is { Exists: true } current ? current.Length : 0;
        if (!await quotas.TryHoldAsync(grant.OwnerId, room, size - replaced, context.RequestAborted).ConfigureAwait(false))
        {
            return QuotaUsedUp();
        }

        // Asked again after these waits: another program of the server may have written there. From here on, a name found free is
        // not replaced either.
        if (!preconditions.IsEmpty && !preconditions.Allow(grant.FullPath))
        {
            return WritePreconditions.Refusal();
        }

        var replaces = overwrite && File.Exists(grant.FullPath);
        var (kept, isBeingRead) = replaces ? await KeepReplacedAsync(context, target, homePath, size, logger).ConfigureAwait(false) : (null, false);
        if (isBeingRead)
        {
            return BeingRead();
        }

        var result = Publish(staged, grant, relative, replaces, logger);
        if (result is Created<FileEntry>)
        {
            // Counted at once, in place of what the upload held. A replaced file kept as a version still counts.
            quotas.Added(grant.OwnerId, room, kept is null ? size - replaced : size);
        }

        if (kept is null)
        {
            return result;
        }

        if (result is not Created<FileEntry>)
        {
            await PutBackAsync(target, kept, logger).ConfigureAwait(false);
            return result;
        }

        await versions.TrimAsync(grant.OwnerId, homePath, CancellationToken.None).ConfigureAwait(false);
        return result;
    }

    private static async Task<(KeptVersion? Kept, bool IsBeingRead)> KeepReplacedAsync(HttpContext context, UploadTarget target, string homePath, long size, ILogger logger)
    {
        try
        {
            return (await target.Versions.KeepAsync(target.Grant, homePath, context.User.Identity?.Name ?? string.Empty, target.Room, size, context.RequestAborted).ConfigureAwait(false), false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Windows refuses to move a file another request is reading. A read-only file or a denied permission gives the same
            // error and would repeat: the log tells them apart. The file is still in place.
            LogReplaceRefused(logger, exception, target.Relative.Value);
            return (null, true);
        }
    }

    // The body may have taken long: a share is asked again, or what it no longer gives could still be written. A new file does not
    // inherit the share of the one its path had before.
    private static async Task<IResult?> RefuseNowAsync(HttpContext context, UploadTarget target, string homePath)
    {
        if (await target.Followers.Resolver.RefuseIfTakenBackAsync(context, target.Grant, target.Relative).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        if (await RefuseReplaceAsync(context, target.Followers.Resolver, target.Grant, target.Relative).ConfigureAwait(false) is { } isProtected)
        {
            return isProtected;
        }

        if (!File.Exists(target.Grant.FullPath))
        {
            await target.Followers.Paths.ForgetFileShareAsync(target.Grant.OwnerId, homePath, context.RequestAborted).ConfigureAwait(false);
        }

        return null;
    }

    private static async Task PutBackAsync(UploadTarget target, KeptVersion kept, ILogger logger)
    {
        try
        {
            await target.Versions.ReturnAsync(kept, target.Grant).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing is lost: the previous content stays listed as a version, which the user can restore.
            LogReturnFailed(logger, exception, target.Relative.Value);
            await target.Followers.Journal.RecordAsync(target.Grant.OwnerId, target.Grant.HomePathOf(target.Relative)).ConfigureAwait(false);
        }
    }

    private static IResult Publish(string staged, FileAccessGrant grant, RelativePath relative, bool overwrite, ILogger logger)
    {
        try
        {
            // One rename on the same disk: readers see the old file or the new one, never a partial one.
            File.Move(staged, grant.FullPath, overwrite);
        }
        catch (Exception exception) when ((exception is IOException && (File.Exists(grant.FullPath) || Directory.Exists(grant.FullPath)))
            || (exception is UnauthorizedAccessException && Directory.Exists(grant.FullPath)))
        {
            // Another upload or a new folder took the name between the checks and the rename. This upload is refused. Windows
            // reports a folder in the way as a denied access when replacing, and as an existing name otherwise.
            return Conflict("A file or folder with this name was created meanwhile.");
        }
        catch (DirectoryNotFoundException)
        {
            // The parent folder was removed during the upload.
            return FolderNotFound();
        }
        catch (UnauthorizedAccessException exception) when (OperatingSystem.IsWindows() && overwrite && File.Exists(grant.FullPath))
        {
            // Windows refuses to replace a file another request is reading (a download, a thumbnail). Linux allows it. The same
            // error comes from a read-only file or a denied permission, which would then repeat: the log tells them apart.
            LogReplaceRefused(logger, exception, relative.Value);
            return BeingRead();
        }

        return TypedResults.Created($"/api/files/content?path={Uri.EscapeDataString(relative.Value)}", FileEntry.Of(new FileInfo(grant.FullPath)));
    }

    internal static IResult DiskFull() =>
        TypedResults.Problem(
            "The disk that holds your files is almost full. The administrator must free space first.",
            statusCode: StatusCodes.Status507InsufficientStorage,
            title: "Not enough space.");

    internal static IResult QuotaUsedUp() =>
        TypedResults.Problem(
            "The storage quota of this space is used up: delete files and empty the trash, or ask the administrator for more space.",
            statusCode: StatusCodes.Status507InsufficientStorage,
            title: "Storage quota reached.");

    private static IResult FolderNotFound() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This folder does not exist.");

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: "The name is taken.");

    // Not a conflict: the name is right, and a program that synchronises only has to try again later.
    private static IResult BeingRead() =>
        TypedResults.Problem("Try again in a moment.", statusCode: StatusCodes.Status423Locked, title: "The file is being read.");

    private static IResult Interrupted() =>
        TypedResults.Problem("The upload stopped before its end. Send the file again.", statusCode: StatusCodes.Status400BadRequest, title: "The upload was interrupted.");

    private static IResult TooLarge(long maximum) =>
        TypedResults.Problem($"A file cannot be larger than {maximum} bytes.", statusCode: StatusCodes.Status413PayloadTooLarge, title: "The file is too large.");
}

/// <summary>How copying an upload body ended.</summary>
internal enum CopyOutcome
{
    Complete,
    TooLarge,
    DiskFull,
    QuotaUsedUp,
    Interrupted,
}

/// <summary>Keeps the free space the readiness check asks for on the disk an upload writes to, and the owner's quota.</summary>
/// <param name="Reader">Reads the free space.</param>
/// <param name="Folder">A folder on the disk.</param>
/// <param name="MinimumBytes">Space that must stay free.</param>
/// <param name="QuotaBytes">Bytes the quota of the space's owner still allows for this upload.</param>
internal sealed record UploadSpace(IFreeSpaceReader Reader, string Folder, long MinimumBytes, long QuotaBytes)
{
    /// <summary>Whether <paramref name="bytes"/> more can be written, and true when the system cannot tell the free space.</summary>
    public bool Allows(long bytes) => Reader.GetAvailableBytes(Folder) is not { } available || available - bytes >= MinimumBytes;
}

/// <summary>Where an upload goes, how a file it replaces is kept, and the condition the client set on replacing it.</summary>
internal sealed record UploadTarget(FileAccessGrant Grant, RelativePath Relative, bool Overwrite, FileVersionStore Versions, WritePreconditions Preconditions, UploadFollowers Followers, QuotaReservation Room);

/// <summary>What must learn of a file that took its place, the shares of its path and the journal of changes, and what still allows it.</summary>
internal sealed record UploadFollowers(HomePathFollower Paths, FileChangeJournal Journal, FileRequestResolver Resolver);
