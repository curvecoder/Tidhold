using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>What changed since a cursor.</summary>
/// <param name="Cursor">Where the client stands once it has read these entries, or null when it must read everything again.</param>
/// <param name="Reset">
/// Whether the cursor is unknown here, because it is too old or because the server went back to a backup. The client reads the
/// whole tree and deletes nothing for that round: a file absent from a restored server is not a deleted file.
/// </param>
/// <param name="More">Whether other changes wait for another request.</param>
/// <param name="Entries">Each path that changed, as it is now. Of a folder, everything below may have changed too.</param>
internal sealed record SyncChanges(string? Cursor, bool Reset, bool More, IReadOnlyList<SyncEntry> Entries)
{
    /// <summary>The answer to a cursor that is unknown here.</summary>
    public static readonly SyncChanges StartAgain = new(null, Reset: true, More: false, []);
}

/// <summary>What an app password opens.</summary>
/// <param name="Space">
/// The same for each password of the same folder of the same account, or for each reading of the same share. It names neither.
/// </param>
/// <param name="Right"><c>owner</c>, or the right given on the share.</param>
/// <param name="OnlyFile">Name of the file, for a share of one file.</param>
/// <param name="Protected">Folders whose files cannot be changed for now, or one empty path when the whole space is protected (ADR 0076).</param>
internal sealed record SyncSpace(string Space, string Right, string? OnlyFile, IReadOnlyList<string> Protected);

/// <summary>Routes a synchronisation client reads (ADR 0059).</summary>
internal static class SyncEndpoints
{
    /// <summary>
    /// Tells which files the password opens. Paths are told from there: a client given a password of another folder would
    /// otherwise take the files of that folder for those it already has, and replace or delete them.
    /// </summary>
    public static async Task<IResult> SpaceAsync(HttpContext context, FileRequestResolver resolver, FolderProtection protection)
    {
        var (root, _, failure) = await resolver.ResolveListedAsync(context, string.Empty).ConfigureAwait(false);
        if (root is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        // A share stays the same one when its owner renames the folder.
        var named = FileRequestResolver.ShareIdOf(context) is { } share ? $"share/{share:N}" : $"{root.OwnerId:N}/{root.SpaceFolder}";
        return TypedResults.Ok(new SyncSpace(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(named))),
            ShareRightText.Of(root.Access),
            root.OnlyEntry,
            await protection.LockedInAsync(root, context.RequestAborted).ConfigureAwait(false)));
    }

    /// <summary>
    /// Lists a folder and everything below it, one JSON object per line. The first line holds the cursor, read before the
    /// disk, so that a change made meanwhile is told again rather than missed. The last one says the listing is complete:
    /// without it, a client must not take an absent file for a deleted one.
    /// </summary>
    public static async Task<IResult> TreeAsync(
        HttpContext context, string? path, FileRequestResolver resolver, FileChangeJournal journal, FileNameRules rules, SyncListingSlots slots, IOptions<SyncOptions> options)
    {
        var (grant, relative, failure) = await resolver.ResolveListedAsync(context, path).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var folder = new DirectoryInfo(grant.FullPath);
        if (!folder.Exists)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This folder does not exist.");
        }

        if (slots.TryTake(grant.UserId, options.Value.MaximumConcurrentListings) is not { } slot)
        {
            return TypedResults.Problem(
                "Other devices of this account list its files. Try again in a moment.", statusCode: StatusCodes.Status429TooManyRequests, title: "Too many listings at once.");
        }

        // Given back with the response, which is written after this method returns.
        context.Response.RegisterForDispose(slot);
        var cursor = await journal.LatestAsync(grant.OwnerId, context.RequestAborted).ConfigureAwait(false);
        var dates = await journal.OriginalDatesBelowAsync(grant.OwnerId, grant.HomePathOf(relative), context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Stream(
            output => SyncTreeWriter.WriteAsync(
                output, new SyncTree(folder, relative, grant, dates, rules), cursor, () => IsStillThereAsync(context, resolver, grant), context.RequestAborted),
            "application/x-ndjson");
    }

    /// <summary>One entry as it is now. A client asks before it deletes a copy whose file a listing does not show.</summary>
    public static async Task<IResult> EntryAsync(HttpContext context, string? path, FileRequestResolver resolver, SyncEntryReader reader)
    {
        var (root, _, failure) = await resolver.ResolveListedAsync(context, string.Empty).ConfigureAwait(false);
        if (root is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        var entry = await reader.ReadAsync(context, path ?? string.Empty).ConfigureAwait(false);
        return await IsStillThereAsync(context, resolver, root).ConfigureAwait(false) ? TypedResults.Ok(entry) : WentAway();
    }

    /// <summary>The SHA-256 of each block of a file, for a client that may already have the same one.</summary>
    public static async Task<IResult> DigestsAsync(
        HttpContext context, string? path, FileRequestResolver resolver, SyncListingSlots slots, IOptions<SyncOptions> options, IOptions<FilesOptions> files)
    {
        var (grant, _, failure) = await resolver.ResolveAsync(context, path, SpaceAccess.Read).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (!File.Exists(grant.FullPath))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This file does not exist.");
        }

        if (slots.TryTakeComparison(grant.UserId, options.Value.MaximumConcurrentListings) is not { } slot)
        {
            return TypedResults.Problem(
                "Other devices of this account compare their files. Try again in a moment.", statusCode: StatusCodes.Status429TooManyRequests, title: "Too many comparisons at once.");
        }

        context.Response.RegisterForDispose(slot);
        var file = new FileStream(grant.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);
        context.Response.RegisterForDispose(file);
        return TypedResults.Stream(
            output => SyncDigestWriter.WriteAsync(output, file, options.Value.MaximumPartBytes, files.Value.TransferBufferBytes, context.RequestAborted),
            "application/x-ndjson");
    }

    public static async Task<IResult> ChangesAsync(
        HttpContext context, string? since, FileRequestResolver resolver, SyncEntryReader reader, TidholdDbContext database, IOptions<SyncOptions> options)
    {
        var (root, _, failure) = await resolver.ResolveListedAsync(context, string.Empty).ConfigureAwait(false);
        if (root is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (SyncCursor.Parse(since) is not { } cursor)
        {
            return TypedResults.Ok(SyncChanges.StartAgain);
        }

        var maximum = options.Value.MaximumChangesPerAnswer;
        var lines = await database.FileChanges.AsNoTracking()
            .Where(change => change.OwnerId == root.OwnerId && change.Id >= cursor.Id)
            .OrderBy(change => change.Id)
            .Take(maximum + 2)
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);

        // The line the client stands on is read with those that follow it: a purge between two reads would hide the lines it took.
        if (lines.Count == 0 || lines[0].Id != cursor.Id || lines[0].Mark != cursor.Mark)
        {
            return TypedResults.Ok(SyncChanges.StartAgain);
        }

        lines.RemoveAt(0);
        var more = lines.Count > maximum;
        var read = more ? lines[..maximum] : lines;
        var entries = new List<SyncEntry>();
        foreach (var path in read.Select(line => SyncPaths.SeenFrom(root, line.Path)).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            entries.Add(await reader.ReadAsync(context, path).ConfigureAwait(false));
        }

        // A disk that went away while the entries were read makes every one of them look deleted.
        if (!await IsStillThereAsync(context, resolver, root).ConfigureAwait(false))
        {
            return WentAway();
        }

        var last = read.Count == 0 ? cursor : new SyncCursor(read[^1].Id, read[^1].Mark);
        return TypedResults.Ok(new SyncChanges(last.ToString(), Reset: false, more, entries));
    }

    // Whether the space a request started with is still at the same place, on a disk that answers. Neither a detached disk nor
    // a home moved to another disk while it was read (ADR 0013) may pass for deleted files.
    private static async Task<bool> IsStillThereAsync(HttpContext context, FileRequestResolver resolver, FileAccessGrant started)
    {
        var (now, _, _) = await resolver.ResolveListedAsync(context, string.Empty).ConfigureAwait(false);
        return now is not null && string.Equals(now.RootPath, started.RootPath, StringComparison.Ordinal) && string.Equals(now.OnlyEntry, started.OnlyEntry, StringComparison.Ordinal);
    }

    private static IResult WentAway() =>
        TypedResults.Problem(
            "The disk that holds these files changed or went away during the request.", statusCode: StatusCodes.Status503ServiceUnavailable, title: "Your files are unavailable.");
}
