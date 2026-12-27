using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>A file or folder whose name holds the searched text.</summary>
/// <param name="Share">Share that holds the entry, and null for the user's home.</param>
/// <param name="ShareName">Name of the shared folder, for the results in a share.</param>
/// <param name="OwnerName">Display name of the account that shared it.</param>
/// <param name="Path">Path from the top of the home or of the share, with <c>/</c> between names.</param>
internal sealed record SearchResult(Guid? Share, string? ShareName, string? OwnerName, string Path, string Name, bool IsFolder, long? Size, DateTimeOffset ModifiedAt);

/// <summary>The results, and whether the search stopped before reading everything or found more than it returns.</summary>
internal sealed record SearchAnswer(IReadOnlyList<SearchResult> Results, bool Truncated);

/// <summary>Search by name in the home and in the folders shared with the user (ADR 0030).</summary>
internal static class FileSearchEndpoints
{
    // Links are not followed: their targets are outside what the user may read (ADR 0008).
    private static readonly EnumerationOptions WalkOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
        MatchType = MatchType.Simple,
    };

    public static async Task<IResult> SearchAsync(
        HttpContext context,
        string? q,
        UserManager<TidholdUser> users,
        FileAccessPolicy policy,
        ShareCatalog catalog,
        SearchSlots slots,
        IOptions<SearchOptions> options)
    {
        var limits = options.Value;
        var text = (q ?? string.Empty).Trim();
        if (text.Length < limits.MinimumQueryLength || text.Length > limits.MaximumQueryLength)
        {
            return TypedResults.Problem(
                $"Search for {limits.MinimumQueryLength} to {limits.MaximumQueryLength} characters.",
                statusCode: StatusCodes.Status400BadRequest,
                title: "The search text is not valid.");
        }

        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        using var slot = slots.TryTake(userId, limits.MaximumConcurrentPerUser);
        if (slot is null)
        {
            return TypedResults.Problem(
                $"You already run {limits.MaximumConcurrentPerUser} searches. Wait for one to finish.",
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too many searches at once.");
        }

        var places = await PlacesAsync(userId, policy, catalog, context.RequestAborted).ConfigureAwait(false);

        // Reading the names of a large home takes seconds and never waits: on a thread of its own, or the few threads that
        // answer the other requests of a small server would be kept busy.
        var search = new Search(text, limits, context.RequestAborted);
        await Task.Factory.StartNew(
            () => places.ForEach(place => search.Walk(place.Root, place.OnlyEntry, place.PlaceOf)),
            context.RequestAborted,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).ConfigureAwait(false);
        return TypedResults.Ok(new SearchAnswer(search.Results, search.Truncated));
    }

    // The home, then each folder shared with the user, through the same policy as every file request.
    private static async Task<List<(string Root, string? OnlyEntry, Func<string, SearchPlace> PlaceOf)>> PlacesAsync(
        Guid userId, FileAccessPolicy policy, ShareCatalog catalog, CancellationToken cancellationToken)
    {
        var places = new List<(string Root, string? OnlyEntry, Func<string, SearchPlace> PlaceOf)>();
        var home = await policy.AuthorizeAsync(userId, FileSpace.Home, RelativePath.Root, SpaceAccess.Read, cancellationToken).ConfigureAwait(false);
        if (home.Grant is { } homeGrant)
        {
            places.Add((homeGrant.FullPath, null, path => new SearchPlace(null, null, null, path)));
        }

        foreach (var share in await catalog.IncomingAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            var decision = await policy.AuthorizeAsync(userId, FileSpace.Share(share.Id), RelativePath.Root, SpaceAccess.Read, SpaceRoot.SingleEntry, cancellationToken).ConfigureAwait(false);
            if (decision.Grant is { } grant)
            {
                places.Add((grant.FullPath, grant.OnlyEntry, path => new SearchPlace(share.Id, share.Name, share.OwnerName, path)));
            }
        }

        return places;
    }

    private sealed record SearchPlace(Guid? Share, string? ShareName, string? OwnerName, string Path);

    private sealed class Search(string text, SearchOptions limits, CancellationToken cancellationToken)
    {
        private static readonly CompareInfo Names = CultureInfo.InvariantCulture.CompareInfo;

        private readonly bool _isPlainText = Ascii.IsValid(text);
        private int scanned;

        public List<SearchResult> Results { get; } = [];

        public bool Truncated { get; private set; }

        // "ete" finds "Été". The comparison that ignores accents is slow, and useless between two plain names: most of them are.
        private bool Matches(string name) =>
            name.Contains(text, StringComparison.OrdinalIgnoreCase)
            || (!(_isPlainText && Ascii.IsValid(name)) && Names.IndexOf(name, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

        /// <summary>Looks through <paramref name="root"/>, or at its <paramref name="onlyEntry"/> alone for a share of one file.</summary>
        public void Walk(string root, string? onlyEntry, Func<string, SearchPlace> placeOf)
        {
            if (Truncated || !Directory.Exists(root))
            {
                return;
            }

            var entries = onlyEntry is null
                ? new DirectoryInfo(root).EnumerateFileSystemInfos("*", WalkOptions)
                : [new FileInfo(Path.Combine(root, onlyEntry))];
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++scanned > limits.MaximumScannedEntries)
                {
                    Truncated = true;
                    return;
                }

                if (!Matches(entry.Name))
                {
                    continue;
                }

                if (Results.Count == limits.MaximumResults)
                {
                    Truncated = true;
                    return;
                }

                if (ResultOf(root, entry, placeOf) is { } result)
                {
                    Results.Add(result);
                }
            }
        }

        private static SearchResult? ResultOf(string root, FileSystemInfo entry, Func<string, SearchPlace> placeOf)
        {
            try
            {
                var relative = Path.GetRelativePath(root, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
                var place = placeOf(relative);
                return new SearchResult(
                    place.Share,
                    place.ShareName,
                    place.OwnerName,
                    place.Path,
                    entry.Name,
                    entry is DirectoryInfo,
                    entry is FileInfo file ? file.Length : null,
                    new DateTimeOffset(entry.LastWriteTimeUtc, TimeSpan.Zero));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Deleted or closed to the server since its folder was read. The other results still help.
                return null;
            }
        }
    }
}
