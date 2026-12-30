using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Dav;

/// <summary>MOVE and COPY, whose destination comes from the <c>Destination</c> header (RFC 4918 9.8, 9.9).</summary>
internal static class DavTransferEndpoints
{
    private const long BytesPerMegabyte = 1024 * 1024;

    public static async Task<IResult> MoveAsync(
        HttpContext context, string? path, FileRequestResolver resolver, HomePathFollower follower, TrashStore trash, UserManager<TidholdUser> users, ILoggerFactory loggers)
    {
        var (plan, refusal) = await PlanAsync(context, path, resolver).ConfigureAwait(false);
        if (plan is null)
        {
            return refusal ?? TypedResults.BadRequest();
        }

        // Held over both steps, or another request could take the name once the replaced entry is in the trash.
        using var held = await follower.HoldAsync(plan.Source.OwnerId, plan.Source.HomePathOf(plan.TargetPath), context.RequestAborted).ConfigureAwait(false);

        // Checked before the replaced entry leaves: a move refused for its source must not have trashed the destination.
        refusal = (plan.Replaces ? await SourceRefusalAsync(context, path, resolver).ConfigureAwait(false) : null)
            ?? await ClearDestinationAsync(context, plan, resolver, follower, trash, users, loggers).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var result = await FileOrganizationEndpoints.MoveHeldAsync(context, new MoveRequest(path, plan.TargetPath.Value), resolver, follower, loggers).ConfigureAwait(false);
        return Answer(result, plan.Replaces);
    }

    public static async Task<IResult> CopyAsync(
        HttpContext context,
        string? path,
        FileRequestResolver resolver,
        [AsParameters] CopyServices services,
        TrashStore trash,
        UserManager<TidholdUser> users,
        ILoggerFactory loggers)
    {
        var (plan, refusal) = await PlanAsync(context, path, resolver).ConfigureAwait(false);
        if (plan is null)
        {
            return refusal ?? TypedResults.BadRequest();
        }

        var (target, _, failure) = await resolver.ResolveAsync(context, plan.TargetPath.Value, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (target is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        // A copy writes as much as an upload, so it holds one of the account's upload slots for as long.
        using var slot = services.Slots.TryTake(target.UserId, services.Files.Value.MaximumConcurrentUploadsPerUser);
        if (slot is null)
        {
            return TypedResults.Problem(
                $"You already send {services.Files.Value.MaximumConcurrentUploadsPerUser} files. Wait for one to finish.",
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too many uploads at once.");
        }

        var staging = new CopyStaging(target, loggers.CreateLogger(typeof(DavTransferEndpoints)));
        try
        {
            var (size, reservation, staged) = await StageAsync(plan, target, staging, services, context.RequestAborted).ConfigureAwait(false);

            // Held until the copy is counted in the usage: freed sooner, another copy running at once could take the same room.
            using var held = reservation;
            if (staged is not null || reservation is null)
            {
                return staged ?? NotEnoughSpace();
            }

            return await PublishAsync(context, plan, target, staging, new StagedCopy(size, reservation), resolver, services, trash, users, loggers).ConfigureAwait(false);
        }
        finally
        {
            staging.Remove();
        }
    }

    private static async Task<IResult> PublishAsync(
        HttpContext context,
        TransferPlan plan,
        FileAccessGrant target,
        CopyStaging staging,
        StagedCopy copy,
        FileRequestResolver resolver,
        CopyServices services,
        TrashStore trash,
        UserManager<TidholdUser> users,
        ILoggerFactory loggers)
    {
        // The entry it replaces goes to the trash only once the copy is known to fit, so a refused copy changes nothing.
        using var held = await services.Follower.HoldAsync(target.OwnerId, target.HomePathOf(plan.TargetPath), context.RequestAborted).ConfigureAwait(false);
        var refusal = await TargetRefusalAsync(context, plan, target, resolver).ConfigureAwait(false)
            ?? await ClearDestinationAsync(context, plan, resolver, services.Follower, trash, users, loggers).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        // Someone may have made an entry there while the copy was staged. It keeps its shares, links and versions.
        if (File.Exists(target.FullPath) || Directory.Exists(target.FullPath))
        {
            return TypedResults.StatusCode(StatusCodes.Status412PreconditionFailed);
        }

        await services.Follower.ForgetAsync(target.OwnerId, target.HomePathOf(plan.TargetPath), context.RequestAborted).ConfigureAwait(false);
        if (staging.Publish(plan.SourceIsFolder) is { } taken)
        {
            return taken;
        }

        services.Quotas.Added(target.OwnerId, copy.Reservation, copy.Size);
        await services.Journal.RecordAsync(target.OwnerId, target.HomePathOf(plan.TargetPath)).ConfigureAwait(false);
        return plan.Replaces ? TypedResults.NoContent() : TypedResults.Created();
    }

    /// <summary>A copy that waits to take its place, and what it holds of the quota.</summary>
    private sealed record StagedCopy(long Size, QuotaReservation Reservation);

    // Copies into the staging folder and measures what was written: a folder can grow while it is copied, and the
    // quota and the disk floor are checked against the copy itself, not against the size measured before.
    private static async Task<(long Size, QuotaReservation? Reservation, IResult? Refusal)> StageAsync(
        TransferPlan plan, FileAccessGrant target, CopyStaging staging, CopyServices services, CancellationToken cancellationToken)
    {
        QuotaReservation? reservation = null;
        var handedOver = false;
        try
        {
            var expected = plan.SourceIsFolder ? await HomeMoveCopier.MeasureAsync(plan.Source.FullPath, cancellationToken).ConfigureAwait(false) : new FileInfo(plan.Source.FullPath).Length;
            reservation = await services.Quotas.ReserveAsync(target.OwnerId, expected, cancellationToken).ConfigureAwait(false);
            var space = new UploadSpace(services.FreeSpace, target.LocationRootPath, services.Storage.Value.MinimumFreeSpaceMegabytes * BytesPerMegabyte, reservation.RemainingBytes);
            if (expected > space.QuotaBytes || !space.Allows(expected))
            {
                return Refused(NotEnoughSpace());
            }

            await staging.CopyAsync(plan.Source.FullPath, plan.SourceIsFolder, services.Copier, cancellationToken).ConfigureAwait(false);
            var written = plan.SourceIsFolder ? await HomeMoveCopier.MeasureAsync(staging.Path, cancellationToken).ConfigureAwait(false) : new FileInfo(staging.Path).Length;
            if (!space.Allows(0) || !await services.Quotas.TryHoldAsync(target.OwnerId, reservation, written, cancellationToken).ConfigureAwait(false))
            {
                return Refused(NotEnoughSpace());
            }

            handedOver = true;
            return (written, reservation, null);
        }
        catch (HomeMoveException exception)
        {
            // A link inside the folder, an entry the server cannot read, or a folder that kept changing: nothing is published.
            return Refused(TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status409Conflict, title: "This folder cannot be copied."));
        }
        finally
        {
            // The caller receives the reservation only with a staged copy. Any other way out releases it here, or the room it
            // holds would stay taken until the server restarts.
            if (!handedOver)
            {
                reservation?.Dispose();
            }
        }
    }

    private static (long Size, QuotaReservation? Reservation, IResult? Refusal) Refused(IResult refusal) => (0, null, refusal);

    private static ProblemHttpResult NotEnoughSpace() =>
        TypedResults.Problem("The copy does not fit in the storage quota or on the disk.", statusCode: StatusCodes.Status507InsufficientStorage, title: "Not enough space.");

    private static async Task<(TransferPlan? Plan, IResult? Refusal)> PlanAsync(HttpContext context, string? path, FileRequestResolver resolver)
    {
        if (DavPaths.DestinationIsAnotherPlace(context))
        {
            // The home and each share are separate spaces: a client copies across them by downloading and sending again.
            return (null, TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway, title: "The destination is in another WebDAV folder of this server."));
        }

        if (DavPaths.DestinationOf(context) is not { } destination)
        {
            return (null, TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The Destination header must name a path in the same WebDAV folder."));
        }

        var (source, sourcePath, isFolder, sourceFailure) = await ResolveSourceAsync(context, path, resolver).ConfigureAwait(false);
        if (source is null)
        {
            return (null, sourceFailure);
        }

        var (target, targetPath, targetFailure) = await resolver.ResolveAsync(context, destination, SpaceAccess.Read).ConfigureAwait(false);
        if (target is null)
        {
            return (null, targetFailure);
        }

        if (sourcePath.IsRoot || targetPath.IsRoot || sourcePath.Equals(targetPath))
        {
            return (null, TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The source and the destination must be two entries below the top folder."));
        }

        if (sourcePath.Value.StartsWith(targetPath.Value + "/", FileOrganizationEndpoints.PathComparison))
        {
            // Replacing a folder that holds the source would trash the source with it.
            return (null, TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "The destination holds the source."));
        }

        if (isFolder && targetPath.Value.StartsWith(sourcePath.Value + "/", FileOrganizationEndpoints.PathComparison))
        {
            return (null, TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "A folder cannot be copied or moved into itself."));
        }

        if (!Directory.Exists(Path.GetDirectoryName(target.FullPath)))
        {
            return (null, TypedResults.Conflict());
        }

        // Windows file systems ignore case: renaming "a.txt" to "A.txt" names the same entry, which is not replaced.
        var sameEntry = OperatingSystem.IsWindows() && string.Equals(source.FullPath, target.FullPath, StringComparison.OrdinalIgnoreCase);
        var replaces = !sameEntry && (File.Exists(target.FullPath) || Directory.Exists(target.FullPath));
        if (replaces && !DavPaths.MayOverwrite(context))
        {
            return (null, TypedResults.StatusCode(StatusCodes.Status412PreconditionFailed));
        }

        return (new TransferPlan(source, sourcePath, isFolder, targetPath, replaces), null);
    }

    // The entry the request names, which must exist. Its If-Match condition applies to it (RFC 9110 13.1): the destination has
    // the Overwrite header instead.
    private static async Task<(FileAccessGrant? Source, RelativePath Path, bool IsFolder, IResult? Refusal)> ResolveSourceAsync(
        HttpContext context, string? path, FileRequestResolver resolver)
    {
        var (source, sourcePath, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (source is null)
        {
            return (null, sourcePath, false, failure);
        }

        var isFolder = Directory.Exists(source.FullPath);
        if (!isFolder && !File.Exists(source.FullPath))
        {
            return (null, sourcePath, false, TypedResults.NotFound());
        }

        return WritePreconditions.Of(context.Request).Allow(source.FullPath)
            ? (source, sourcePath, isFolder, null)
            : (null, sourcePath, false, WritePreconditions.Refusal());
    }

    // Why the source may not leave its place, as the move itself will check once the destination is free.
    private static async Task<IResult?> SourceRefusalAsync(HttpContext context, string? path, FileRequestResolver resolver)
    {
        var (source, relative, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (source is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (!File.Exists(source.FullPath) && !Directory.Exists(source.FullPath))
        {
            return TypedResults.NotFound();
        }

        return WritePreconditions.Of(context.Request).Allow(source.FullPath)
            ? await resolver.RefuseIfProtectedAsync(context, source, relative).ConfigureAwait(false)
            : WritePreconditions.Refusal();
    }

    // A long copy may end after the right to write was taken back, a lock was taken, or the folder it goes to was moved.
    private static async Task<IResult?> TargetRefusalAsync(HttpContext context, TransferPlan plan, FileAccessGrant staged, FileRequestResolver resolver)
    {
        var (target, _, failure) = await resolver.ResolveAsync(context, plan.TargetPath.Value, SpaceAccess.Write, FileLockScope.EntryAndBelow).ConfigureAwait(false);
        if (target is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        return string.Equals(target.FullPath, staged.FullPath, StringComparison.Ordinal) && Directory.Exists(Path.GetDirectoryName(target.FullPath))
            ? null
            : TypedResults.Conflict();
    }

    // The replaced entry goes to the trash, like a delete, so an overwrite can be undone.
    private static async Task<IResult?> ClearDestinationAsync(
        HttpContext context, TransferPlan plan, FileRequestResolver resolver, HomePathFollower follower, TrashStore trash, UserManager<TidholdUser> users, ILoggerFactory loggers)
    {
        if (!plan.Replaces)
        {
            return null;
        }

        var deleted = await FileOrganizationEndpoints.DeleteHeldAsync(context, plan.TargetPath.Value, resolver, follower, trash, users, loggers).ConfigureAwait(false);
        return deleted is NoContent ? null : deleted;
    }

    private static IResult Answer(IResult result, bool replaced) => result switch
    {
        Ok<FileEntry> => replaced ? TypedResults.NoContent() : TypedResults.Created(),
        ProblemHttpResult { StatusCode: StatusCodes.Status404NotFound } => TypedResults.Conflict(),
        _ => result,
    };

    /// <summary>A checked MOVE or COPY: where from, where to, and whether an entry there is replaced.</summary>
    private sealed record TransferPlan(FileAccessGrant Source, RelativePath SourcePath, bool SourceIsFolder, RelativePath TargetPath, bool Replaces);
}

/// <summary>The services a COPY needs beyond the request, gathered so the handler stays readable.</summary>
internal sealed record CopyServices(
    UploadSlots Slots,
    IOptions<FilesOptions> Files,
    StorageQuotaService Quotas,
    IFreeSpaceReader FreeSpace,
    IOptions<StorageOptions> Storage,
    IFolderCopier Copier,
    HomePathFollower Follower,
    Sync.FileChangeJournal Journal);
