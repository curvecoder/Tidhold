using System.Security.Cryptography;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Sync;

/// <summary>Where an upload in parts stands.</summary>
/// <param name="Id">Names the upload in the next requests.</param>
/// <param name="Received">Bytes the server holds for sure. The next part starts there.</param>
/// <param name="Size">Length of the whole file.</param>
/// <param name="MaximumPartBytes">Largest part one request may send.</param>
internal sealed record PartialUploadState(Guid Id, long Received, long Size, long MaximumPartBytes);

/// <summary>What the routes of uploads in parts need.</summary>
internal sealed record PartialUploadServices(
    FileRequestResolver Resolver,
    HomePathFollower Follower,
    PartialUploadStore Store,
    PartialUploadGate Gate,
    UploadSlots Slots,
    IFreeSpaceReader FreeSpace,
    IOptions<FilesOptions> Files,
    IOptions<StorageOptions> Storage,
    IOptions<SyncOptions> Sync,
    StorageQuotaService Quotas,
    FileVersionStore Versions,
    FileChangeJournal Journal,
    ILoggerFactory Loggers);

/// <summary>
/// Uploads that survive a cut (ADR 0059): the client begins one, sends its parts in order, each with its digest, asks where it
/// stands after an interruption, then publishes the whole. Nothing shows in the home before that.
/// </summary>
internal static class PartialUploadEndpoints
{
    /// <summary>Header of a part: the SHA-256 of its bytes in base64.</summary>
    public const string DigestHeader = "Tidhold-Sha256";

    private const long BytesPerMegabyte = 1024 * 1024;

    public static async Task<IResult> BeginAsync(HttpContext context, string? path, long size, [AsParameters] PartialUploadServices services)
    {
        var (grant, relative, failure) = await services.Resolver.ResolveAsync(context, path, SpaceAccess.Write).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (size < 1)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The size of the file is not valid.");
        }

        if ((FileEndpoints.CheckTarget(grant, relative, overwrite: true, WritePreconditions.Of(context.Request))
            ?? await FileEndpoints.RefuseReplaceAsync(context, services.Resolver, grant, relative).ConfigureAwait(false)) is { } refusal)
        {
            return refusal;
        }

        // One at a time per account, or several could each find room for one more.
        using var hold = services.Gate.TryTake(grant.OwnerId);
        if (hold is null)
        {
            return Busy();
        }

        var (count, pending, received) = await services.Store.PendingAsync(grant.OwnerId, context.RequestAborted).ConfigureAwait(false);
        if (count >= services.Sync.Value.MaximumPendingUploads)
        {
            return TypedResults.Problem(
                "Finish or give up the uploads that wait before you begin another one.", statusCode: StatusCodes.Status429TooManyRequests, title: "Too many unfinished uploads.");
        }

        // The uploads that wait will need their room too, or the last one would arrive whole only to be refused.
        using var reservation = await services.Quotas.ReserveAsync(grant.OwnerId, size, context.RequestAborted, received, ReplacedBytes(grant) - pending).ConfigureAwait(false);
        if (FileEndpoints.CheckSize(size, services.Files.Value, SpaceOf(services, grant, reservation)) is { } tooLarge)
        {
            return tooLarge;
        }

        var upload = await services.Store.CreateAsync(grant, grant.HomePathOf(relative), size).ConfigureAwait(false);
        return TypedResults.Created($"{Dav.DavPaths.SyncRoot}/uploads/{upload.Id}", StateOf(upload, services));
    }

    public static async Task<IResult> StateAsync(HttpContext context, Guid id, [AsParameters] PartialUploadServices services)
    {
        var (upload, _, _, failure) = await OpenAsync(context, id, SpaceAccess.Read, services).ConfigureAwait(false);
        return upload is null ? failure : TypedResults.Ok(StateOf(upload, services));
    }

    public static async Task<IResult> PartAsync(HttpContext context, Guid id, long offset, [AsParameters] PartialUploadServices services)
    {
        using var hold = services.Gate.TryTake(id);
        if (hold is null)
        {
            return Busy();
        }

        var (upload, grant, _, failure) = await OpenAsync(context, id, SpaceAccess.Write, services).ConfigureAwait(false);
        if (upload is null || grant is null)
        {
            return failure;
        }

        // The client lost count, or sends again a part whose answer it never got: the state tells it where to go on.
        if (offset != upload.Received)
        {
            return TypedResults.Json(StateOf(upload, services), statusCode: StatusCodes.Status409Conflict);
        }

        var length = context.Request.ContentLength ?? 0;
        if (length < 1 || length > services.Sync.Value.MaximumPartBytes || length > upload.Size - upload.Received || ReadDigest(context.Request) is not { } digest)
        {
            return TypedResults.Problem(
                "A part needs its length, within the file and the largest part allowed, and its SHA-256.", statusCode: StatusCodes.Status400BadRequest, title: "The part is not valid.");
        }

        using var slot = services.Slots.TryTake(grant.UserId, services.Files.Value.MaximumConcurrentUploadsPerUser);
        if (slot is null)
        {
            return FileEndpoints.TooManyUploads(services.Files.Value.MaximumConcurrentUploadsPerUser);
        }

        // Other files may have used the room since the upload began. The parts already here stay for another try.
        using var reservation = await services.Quotas.ReserveAsync(grant.OwnerId, length, context.RequestAborted, upload.Received, ReplacedBytes(grant)).ConfigureAwait(false);
        var space = SpaceOf(services, grant, reservation);
        if (upload.Received + length > space.QuotaBytes)
        {
            return FileEndpoints.QuotaUsedUp();
        }

        if (!space.Allows(length))
        {
            return FileEndpoints.DiskFull();
        }

        if (!await WritePartAsync(context, upload, grant, length, digest, services).ConfigureAwait(false))
        {
            return TypedResults.Problem(
                "The part stopped before its end, or its content is not what its SHA-256 says. Send it again.", statusCode: StatusCodes.Status422UnprocessableEntity, title: "The part did not arrive whole.");
        }

        await services.Store.ReceivedAsync(upload, upload.Received + length).ConfigureAwait(false);
        return TypedResults.Ok(StateOf(upload, services));
    }

    public static async Task<IResult> PublishAsync(HttpContext context, Guid id, [AsParameters] PartialUploadServices services)
    {
        if (!OriginalDate.TryRead(context.Request, out var originalDate))
        {
            return OriginalDate.Refusal();
        }

        using var hold = services.Gate.TryTake(id);
        if (hold is null)
        {
            return Busy();
        }

        var (upload, grant, relative, failure) = await OpenAsync(context, id, SpaceAccess.Write, services).ConfigureAwait(false);
        if (upload is null || grant is null)
        {
            return failure;
        }

        if (upload.Received != upload.Size)
        {
            return TypedResults.Json(StateOf(upload, services), statusCode: StatusCodes.Status409Conflict);
        }

        var preconditions = WritePreconditions.Of(context.Request);
        if (FileEndpoints.CheckTarget(grant, relative, overwrite: true, preconditions) is { } refusal)
        {
            return refusal;
        }

        var staged = upload.FileIn(grant.LocationRootPath);
        if (!File.Exists(staged) || new FileInfo(staged).Length != upload.Size)
        {
            await services.Store.RemoveAsync(upload, grant.LocationRootPath).ConfigureAwait(false);
            return Gone();
        }

        // Holds nothing yet: the publish checks the room the file needs, since other files may have used it meanwhile.
        using var reservation = await services.Quotas.ReserveAsync(grant.OwnerId, 0, context.RequestAborted, upload.Received).ConfigureAwait(false);
        var target = new UploadTarget(grant, relative, Overwrite: true, services.Versions, preconditions, new UploadFollowers(services.Follower, services.Journal, services.Resolver), reservation);
        var result = await FileEndpoints.PublishAsync(context, staged, target, originalDate, services.Quotas, services.Loggers).ConfigureAwait(false);
        if (result is not Created<FileEntry>)
        {
            // The parts stay: a client may publish again once the file is free, or give the upload up.
            return result;
        }

        await services.Store.RemoveAsync(upload, grant.LocationRootPath).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    public static async Task<IResult> GiveUpAsync(HttpContext context, Guid id, [AsParameters] PartialUploadServices services)
    {
        using var hold = services.Gate.TryTake(id);
        if (hold is null)
        {
            return Busy();
        }

        var (upload, grant, _, failure) = await OpenAsync(context, id, SpaceAccess.Write, services).ConfigureAwait(false);
        if (upload is null || grant is null)
        {
            return failure;
        }

        await services.Store.RemoveAsync(upload, grant.LocationRootPath).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    // Finds an upload the way its file would be opened: in the folder the app password sees, on the disk of the home.
    private static async Task<(PartialUpload? Upload, FileAccessGrant? Grant, RelativePath Path, IResult Failure)> OpenAsync(
        HttpContext context, Guid id, SpaceAccess access, PartialUploadServices services)
    {
        var (root, _, rootFailure) = await services.Resolver.ResolveAsync(context, string.Empty, SpaceAccess.Read).ConfigureAwait(false);
        if (root is null)
        {
            return (null, null, RelativePath.Root, rootFailure ?? NotFound());
        }

        if (await services.Store.FindAsync(root.OwnerId, id, context.RequestAborted).ConfigureAwait(false) is not { } upload
            || SyncPaths.BelowSpace(upload.Path, root.SpaceFolder) is not { Length: > 0 } path)
        {
            return (null, null, RelativePath.Root, NotFound());
        }

        var (grant, relative, failure) = await services.Resolver.ResolveAsync(context, path, access).ConfigureAwait(false);
        if (grant is null)
        {
            return (null, null, relative, failure ?? NotFound());
        }

        // The home moved to another disk meanwhile: the parts stayed on the old one, and the upload starts again. Forgotten, or
        // it would keep one of the account's places until it expires.
        if (grant.LocationId != upload.LocationId)
        {
            await services.Store.ForgetAsync(upload).ConfigureAwait(false);
            return (null, null, relative, Gone());
        }

        // A restored backup may count bytes whose file it does not hold. Going on would fill the hole with zeros.
        if (upload.Received > 0 && (new FileInfo(upload.FileIn(grant.LocationRootPath)) is not { Exists: true } waiting || waiting.Length < upload.Received))
        {
            await services.Store.RemoveAsync(upload, grant.LocationRootPath).ConfigureAwait(false);
            return (null, null, relative, Gone());
        }

        return (upload, grant, relative, NotFound());
    }

    private static async Task<bool> WritePartAsync(HttpContext context, PartialUpload upload, FileAccessGrant grant, long length, byte[] digest, PartialUploadServices services)
    {
        var path = upload.FileIn(grant.LocationRootPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? grant.LocationRootPath);
        var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);
        await using (file.ConfigureAwait(false))
        {
            // What a cut part left past the last checked byte is written again.
            file.SetLength(upload.Received);
            file.Seek(0, SeekOrigin.End);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var writer = new StagedFileWriter(file, services.Files.Value.FlushToDiskBytes);
            var written = await FileEndpoints.CopyPartAsync(context.Request.Body, writer, hash, services.Files.Value.TransferBufferBytes, context.RequestAborted).ConfigureAwait(false);
            if (written != length || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), digest))
            {
                return false;
            }

            // On the disk before the row says so: after a power cut, the row never counts bytes the disk does not hold.
            await Task.Run(() => file.Flush(flushToDisk: true), CancellationToken.None).ConfigureAwait(false);
            return true;
        }
    }

    private static byte[]? ReadDigest(HttpRequest request)
    {
        var digest = new byte[SHA256.HashSizeInBytes];
        return Convert.TryFromBase64String(request.Headers[DigestHeader].ToString(), digest, out var length) && length == digest.Length ? digest : null;
    }

    private static long ReplacedBytes(FileAccessGrant grant) => new FileInfo(grant.FullPath) is { Exists: true } file ? file.Length : 0;

    private static UploadSpace SpaceOf(PartialUploadServices services, FileAccessGrant grant, QuotaReservation reservation) =>
        new(services.FreeSpace,
            grant.LocationRootPath,
            services.Storage.Value.MinimumFreeSpaceMegabytes * BytesPerMegabyte,
            reservation.RemainingBytes);

    private static PartialUploadState StateOf(PartialUpload upload, PartialUploadServices services) =>
        new(upload.Id, upload.Received, upload.Size, services.Sync.Value.MaximumPartBytes);

    private static IResult NotFound() =>
        TypedResults.Problem("It was published, given up or left alone for too long.", statusCode: StatusCodes.Status404NotFound, title: "This upload does not exist.");

    private static IResult Gone() =>
        TypedResults.Problem("The files of the account moved to another disk, or the parts are gone. Send the file again.", statusCode: StatusCodes.Status410Gone, title: "This upload cannot go on.");

    private static IResult Busy() =>
        TypedResults.Problem("Another request writes this upload. Ask for its state in a moment.", statusCode: StatusCodes.Status423Locked, title: "This upload is busy.");
}
