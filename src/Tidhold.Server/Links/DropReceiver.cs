using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Storage;
using Tidhold.Server.Sync;

namespace Tidhold.Server.Links;

/// <summary>What one send through a drop link gave: the names received, or why nothing was kept.</summary>
/// <param name="CountedBytes">Bytes the link counted although the files were refused afterwards. Zero in nearly every case.</param>
internal sealed record DropOutcome(IReadOnlyList<string>? Names, int StatusCode, string? Error, long CountedBytes = 0)
{
    public static DropOutcome Refused(int statusCode, string error) => new(null, statusCode, error);
}

/// <summary>
/// Receives the files of a drop link: every file is staged first, and none is placed in the folder unless all of them fit the
/// link, the owner's quota and the disk, so a refused send leaves nothing behind (ADR 0032).
/// </summary>
internal sealed partial class DropReceiver(
    TidholdDbContext database,
    PublicLinkReader reader,
    UploadSlots slots,
    IFreeSpaceReader freeSpace,
    StorageQuotaService quotas,
    FileNameRules rules,
    FileChangeJournal journal,
    HomePathFollower follower,
    IOptions<FilesOptions> files,
    IOptions<StorageOptions> storage,
    IOptions<PublicLinksOptions> links,
    ILogger<DropReceiver> logger)
{
    private const long BytesPerMegabyte = 1024 * 1024;
    private const string FilesField = "files";

    /// <summary>Highest number tried after a name when the visitor's name is taken.</summary>
    private const int MaximumNameNumber = 999;

    /// <summary>The largest request body the drop route accepts.</summary>
    public static long LargestBody(PublicLinksOptions options) =>
        (options.MaximumDropMegabytes * BytesPerMegabyte) + FramingBytes(options);

    public async Task<DropOutcome> ReceiveAsync(HttpContext context, PublicLink link, FileAccessGrant folder)
    {
        if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var type)
            || !string.Equals(type.MediaType.Value, "multipart/form-data", StringComparison.OrdinalIgnoreCase)
            || HeaderUtilities.RemoveQuotes(type.Boundary).Value is not { Length: > 0 } boundary)
        {
            return DropOutcome.Refused(StatusCodes.Status400BadRequest, "Pick the files to send.");
        }

        // The owner's quota is reserved for the length announced. A send without one would reserve nothing, and several at
        // once would each be staged against the same room. Browsers always announce the length of a form.
        if (context.Request.ContentLength is not { } length)
        {
            return DropOutcome.Refused(StatusCodes.Status411LengthRequired, "These files could not be sent. Try again from a browser.");
        }

        var remaining = PublicLinkDrop.RemainingBytes(link);
        if (length > remaining + FramingBytes(links.Value))
        {
            return DropOutcome.Refused(StatusCodes.Status413RequestEntityTooLarge, "These files are more than this link may still receive.");
        }

        // Counted per link, apart from the owner's own uploads: slow visitors must not keep the owner from sending files.
        using var slot = slots.TryTake(link.Id, links.Value.MaximumConcurrentDropsPerLink);
        if (slot is null)
        {
            return DropOutcome.Refused(StatusCodes.Status429TooManyRequests, "Too many files are being sent to this folder. Try again in a moment.");
        }

        if (!new UploadSpace(freeSpace, folder.LocationRootPath, MinimumFreeBytes, long.MaxValue).Allows(length))
        {
            return DropOutcome.Refused(StatusCodes.Status507InsufficientStorage, "The server has no room for these files. Tell the person who sent the link.");
        }

        using var reservation = await quotas.ReserveAsync(link.OwnerId, length, context.RequestAborted).ConfigureAwait(false);
        var staged = new List<StagedFile>();
        try
        {
            var budget = new DropBudget(remaining, reservation.RemainingBytes);
            var refusal = await StageAsync(context, new MultipartReader(boundary, context.Request.Body), folder, budget, staged).ConfigureAwait(false);
            return refusal ?? await PublishAsync(context, link, folder, staged, reservation).ConfigureAwait(false);
        }
        finally
        {
            // Gone already once published. Otherwise the staged files of a refused, failed or aborted send go now.
            DeleteStaged(staged);
        }
    }

    private long MinimumFreeBytes => storage.Value.MinimumFreeSpaceMegabytes * BytesPerMegabyte;

    // Each file part carries its own headers, which the multipart reader caps. They come on top of the bytes of the files.
    private static long FramingBytes(PublicLinksOptions options) => (long)options.MaximumDropFiles * MultipartReader.DefaultHeadersLengthLimit;

    private async Task<DropOutcome?> StageAsync(HttpContext context, MultipartReader reader, FileAccessGrant folder, DropBudget budget, List<StagedFile> staged)
    {
        var uploads = Directory.CreateDirectory(Path.Combine(folder.LocationRootPath, FileEndpoints.UploadsFolder)).FullName;
        long total = 0;
        while (await reader.ReadNextSectionAsync(context.RequestAborted).ConfigureAwait(false) is { } section)
        {
            if (FileNameOf(section) is not { } name)
            {
                continue;
            }

            if (staged.Count == links.Value.MaximumDropFiles)
            {
                return DropOutcome.Refused(StatusCodes.Status400BadRequest, $"Send at most {links.Value.MaximumDropFiles} files at once.");
            }

            // Stored in the composed form the rest of the server uses, so that a name is recognised as taken however it was typed.
            if (RelativePath.Parse(name, rules).Path is not { } parsed)
            {
                return DropOutcome.Refused(StatusCodes.Status400BadRequest, "A file name is not valid. Rename the file and send it again.");
            }

            var space = new UploadSpace(freeSpace, folder.LocationRootPath, MinimumFreeBytes, budget.Smallest - total);
            // Checked before every file: the free space is otherwise read only every few megabytes inside one file.
            if (!space.Allows(0))
            {
                return Refusal(CopyOutcome.DiskFull, budget);
            }

            var path = Path.Combine(uploads, $"{Guid.NewGuid():N}{FileEndpoints.PartialFileExtension}");
            staged.Add(new StagedFile(parsed.Name, path));
            var outcome = await FileEndpoints.CopyBodyAsync(section.Body, path, files.Value, space, context.RequestAborted).ConfigureAwait(false);
            if (Refusal(outcome, budget) is { } refusal)
            {
                return refusal;
            }

            var length = new FileInfo(path).Length;
            if (length == 0)
            {
                // An empty file costs nothing against the amount, so it would let a link that is full still fill the folder.
                return DropOutcome.Refused(StatusCodes.Status400BadRequest, "A file is empty. Empty files are not accepted.");
            }

            total += length;
        }

        return staged.Count == 0 ? DropOutcome.Refused(StatusCodes.Status400BadRequest, "Pick the files to send.") : null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A staged file of a drop link could not be deleted: {Path}. The start-up clean-up of the uploads folder removes it.")]
    private static partial void LogStagedLeft(ILogger logger, Exception exception, string path);

    // One file that cannot be deleted must not leave the others behind.
    private void DeleteStaged(List<StagedFile> staged)
    {
        foreach (var path in staged.Select(file => file.StagedPath))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogStagedLeft(logger, exception, path);
            }
        }
    }

    private static DropOutcome? Refusal(CopyOutcome outcome, DropBudget budget) => outcome switch
    {
        CopyOutcome.TooLarge => DropOutcome.Refused(StatusCodes.Status413RequestEntityTooLarge, "A file is larger than the server accepts."),
        CopyOutcome.QuotaUsedUp when budget.LinkIsSmallest => DropOutcome.Refused(StatusCodes.Status413RequestEntityTooLarge, "These files are more than this link may still receive."),
        CopyOutcome.QuotaUsedUp => DropOutcome.Refused(StatusCodes.Status507InsufficientStorage, "The space of this folder is full. Tell the person who sent the link."),
        CopyOutcome.Interrupted => DropOutcome.Refused(StatusCodes.Status400BadRequest, "The upload stopped before its end. Send the files again."),
        CopyOutcome.DiskFull => DropOutcome.Refused(StatusCodes.Status507InsufficientStorage, "The server has no room for these files. Tell the person who sent the link."),
        _ => null,
    };

    private async Task<DropOutcome> PublishAsync(
        HttpContext context, PublicLink link, FileAccessGrant folder, List<StagedFile> staged, QuotaReservation reservation)
    {
        // The files may have taken hours to arrive. What allowed them at the start is asked again, and holds until they are placed:
        // the folder would otherwise receive them under a name it no longer has, or for an owner who is disabled since.
        using var held = await follower.HoldAsync(link.OwnerId, context.RequestAborted).ConfigureAwait(false);
        var total = staged.Sum(file => new FileInfo(file.StagedPath).Length);
        if (await RefuseNowAsync(link, folder, reservation, total, context.RequestAborted).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        var count = staged.Count;
        var maximumFiles = links.Value.MaximumDropFilesPerLink;

        // Counted before the files are placed, in one statement: two sends at once cannot both use the last room of the link.
        var counted = await database.PublicLinks
            .Where(row => row.Id == link.Id && row.DroppedBytes + total <= row.DropLimitBytes && row.DroppedFiles + count <= maximumFiles)
            .ExecuteUpdateAsync(
                update => update.SetProperty(row => row.DroppedBytes, row => row.DroppedBytes + total).SetProperty(row => row.DroppedFiles, row => row.DroppedFiles + count),
                context.RequestAborted)
            .ConfigureAwait(false);
        if (counted == 0)
        {
            return DropOutcome.Refused(StatusCodes.Status413RequestEntityTooLarge, "These files are more than this link may still receive.");
        }

        var placed = 0L;
        var paths = new List<string>();
        try
        {
            foreach (var file in staged)
            {
                var length = new FileInfo(file.StagedPath).Length;
                if (await PlaceAsync(file, folder, link.OwnerId).ConfigureAwait(false) is not { } name)
                {
                    return DropOutcome.Refused(StatusCodes.Status409Conflict, "This folder has too many files with one of these names.") with { CountedBytes = placed };
                }

                placed += length;
                paths.Add(folder.HomePathOf(name));
            }
        }
        finally
        {
            // Whatever stopped the others, the files already placed are there: they are counted first, whatever follows.
            quotas.Added(link.OwnerId, reservation, placed);
            await journal.RecordAsync(link.OwnerId, paths).ConfigureAwait(false);

            // The link gets back the room of the others.
            if (paths.Count < count)
            {
                await database.PublicLinks.Where(row => row.Id == link.Id)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(row => row.DroppedBytes, row => row.DroppedBytes - (total - placed)).SetProperty(row => row.DroppedFiles, row => row.DroppedFiles - (count - paths.Count)),
                        CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }

        return new DropOutcome(staged.Select(file => file.Name).ToList(), StatusCodes.Status200OK, null);
    }

    private async Task<DropOutcome?> RefuseNowAsync(PublicLink link, FileAccessGrant folder, QuotaReservation reservation, long bytes, CancellationToken cancellationToken)
    {
        if (!await reader.IsStillOpenAsync(link, cancellationToken).ConfigureAwait(false) || !Directory.Exists(folder.FullPath))
        {
            return DropOutcome.Refused(StatusCodes.Status404NotFound, "The link is wrong, has expired or was revoked. Ask the person who sent it for a new one.");
        }

        return await quotas.TryHoldAsync(link.OwnerId, reservation, bytes, cancellationToken).ConfigureAwait(false)
            ? null
            : DropOutcome.Refused(StatusCodes.Status507InsufficientStorage, "The space of this folder is full. Tell the person who sent the link.");
    }

    // A taken name is never replaced: the visitor does not see the folder and must not overwrite what is in it.
    private async Task<RelativePath?> PlaceAsync(StagedFile file, FileAccessGrant folder, Guid ownerId)
    {
        for (var number = 1; number <= MaximumNameNumber; number++)
        {
            var name = number == 1 ? file.Name : NumberedName.Of(file.Name, number, isFolder: false);
            var target = Path.Combine(folder.FullPath, name);
            if (RelativePath.Parse(name, rules).Path is not { } placed || RelativePath.Parse(folder.HomePathOf(placed), rules).Path is null)
            {
                // The name, or the path it makes in this folder, is longer than the rest of the server accepts.
                return null;
            }

            if (File.Exists(target) || Directory.Exists(target))
            {
                continue;
            }

            await follower.ForgetFileShareAsync(ownerId, folder.HomePathOf(placed), CancellationToken.None).ConfigureAwait(false);
            try
            {
                File.Move(file.StagedPath, target, overwrite: false);
                return placed;
            }
            catch (IOException) when (File.Exists(target) || Directory.Exists(target))
            {
                // Another send or a new folder took the name between the check and the move. The next number is tried.
            }
        }

        return null;
    }

    // Browsers send the bare name. Some older ones send the whole path the file had on the visitor's computer.
    private static string? FileNameOf(MultipartSection section)
    {
        if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
            || !disposition.IsFileDisposition()
            || !string.Equals(HeaderUtilities.RemoveQuotes(disposition.Name).Value, FilesField, StringComparison.Ordinal))
        {
            return null;
        }

        var given = disposition.FileNameStar.HasValue ? disposition.FileNameStar.Value : HeaderUtilities.RemoveQuotes(disposition.FileName).Value;
        var name = given?[(given.LastIndexOfAny(['/', '\\']) + 1)..].Trim();
        return string.IsNullOrEmpty(name) ? null : name;
    }

    private sealed record StagedFile(string Name, string StagedPath);

    /// <summary>What the link may still receive and what the owner's quota still allows.</summary>
    private sealed record DropBudget(long LinkBytes, long QuotaBytes)
    {
        public long Smallest => Math.Min(LinkBytes, QuotaBytes);

        public bool LinkIsSmallest => LinkBytes <= QuotaBytes;
    }
}
