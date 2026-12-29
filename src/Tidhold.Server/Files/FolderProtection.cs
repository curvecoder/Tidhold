using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Refuses the changes to what a protected folder holds (ADR 0076). New files and folders are not its business.</summary>
internal sealed class FolderProtection(TidholdDbContext database, ActivityRecorder activity, TimeProvider clock)
{
    /// <summary>Type of the answer that refuses a change, for the clients that show it their own way.</summary>
    public const string ProblemType = "protected-folder";

    /// <summary>
    /// The answer that refuses to replace, rename, move or delete the entry at <paramref name="homePath"/>, or null when nothing
    /// protects it. A folder that contains a protected one is refused too. The owner is told of the attempt.
    /// </summary>
    public async Task<IResult?> RefuseChangeAsync(HttpContext context, FileAccessGrant grant, string homePath)
    {
        var locked = await LockedAsync(grant.OwnerId, context.RequestAborted).ConfigureAwait(false);
        var home = Path.Combine(grant.LocationRootPath, FileAccessPolicy.HomeFolderOf(grant.OwnerId));
        if (locked.Find(path => HomePathFollower.IsAtOrBelow(homePath, path) || HomePathFollower.IsAtOrBelow(path, homePath) || DiskNames.MeetUnderAnotherName(home, homePath, path)) is not { } folder)
        {
            return null;
        }

        // On the site, the owner reads the refusal on the screen. A device or a program of theirs may act without them.
        var isOwner = grant.UserId == grant.OwnerId;
        if (!isOwner || !string.Equals(context.User.Identity?.AuthenticationType, IdentityConstants.ApplicationScheme, StringComparison.Ordinal))
        {
            using var deadline = activity.Deadline();
            await activity.RecordRefusedChangeAsync(grant.OwnerId, folder, isOwner ? null : grant.UserId, deadline.Token).ConfigureAwait(false);
        }

        return Refusal();
    }

    /// <summary>Whether a locked folder is this one or holds it.</summary>
    public async Task<bool> HoldsAsync(Guid ownerId, string homePath, CancellationToken cancellationToken) =>
        (await LockedAsync(ownerId, cancellationToken).ConfigureAwait(false)).Exists(path => HomePathFollower.IsAtOrBelow(homePath, path));

    /// <summary>The locked folders as a space sees them: relative to its top, or an empty path when the whole space is protected.</summary>
    public async Task<IReadOnlyList<string>> LockedInAsync(FileAccessGrant space, CancellationToken cancellationToken)
    {
        // The entry of a share of one file stands for the whole space.
        var top = space.OnlyEntry is { } only && space.SpaceFolder.Length > 0 ? $"{space.SpaceFolder}/{only}" : space.OnlyEntry ?? space.SpaceFolder;
        var locked = await LockedAsync(space.OwnerId, cancellationToken).ConfigureAwait(false);
        if (locked.Exists(path => HomePathFollower.IsAtOrBelow(top, path)))
        {
            return [string.Empty];
        }

        return [.. locked.Where(path => top.Length == 0 || HomePathFollower.IsAtOrBelow(path, top)).Select(path => top.Length == 0 ? path : path[(top.Length + 1)..]).Order(StringComparer.Ordinal)];
    }

    public static ProblemHttpResult Refusal() => TypedResults.Problem(
        "This folder is protected: its files can be neither changed nor deleted. Its owner can unlock it on the site.",
        statusCode: StatusCodes.Status403Forbidden,
        title: "This folder is protected.",
        type: ProblemType);

    private async Task<List<string>> LockedAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var folders = await database.ProtectedFolders.AsNoTracking().Where(folder => folder.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. folders.Where(folder => folder.IsLockedAt(now)).Select(folder => folder.Path)];
    }
}
