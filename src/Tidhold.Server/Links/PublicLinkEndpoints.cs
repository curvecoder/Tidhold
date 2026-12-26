using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Passwords;
using Tidhold.Server.Security;

namespace Tidhold.Server.Links;

/// <summary>The owner's side of public links: create, list and revoke (ADR 0010).</summary>
internal static class PublicLinkEndpoints
{
    private const long BytesPerMegabyte = 1024 * 1024;

    public static async Task<IResult> CreateAsync(
        HttpContext context,
        LinkRequest request,
        FileRequestResolver resolver,
        HomePathFollower follower,
        TidholdDbContext database,
        IPasswordHasher<PublicLink> hasher,
        IOptions<PublicLinksOptions> options,
        TimeProvider clock,
        LeakedPasswordList leaked,
        IOptions<PasswordStorageOptions> passwords,
        PasswordHashingGate hashing)
    {
        // A link through a share would make another owner's data public without them knowing.
        if (context.Request.Query.ContainsKey("share"))
        {
            return Invalid("Links are made on your own files only.");
        }

        var now = clock.GetUtcNow();
        if (Check(request, options.Value, now, password => passwords.Value.RefuseLeakedPasswords && leaked.Contains(password)) is { } invalid)
        {
            return invalid;
        }

        var (grant, relative, failure) = await resolver.ResolveAsync(context, request.Path, SpaceAccess.Owner).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (relative.IsRoot)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Your whole home cannot be made public. Pick a file or a folder.");
        }

        var isFolder = Directory.Exists(grant.FullPath);
        if (!isFolder && !File.Exists(grant.FullPath))
        {
            return NoSuchEntry();
        }

        if (request.Drop && !isFolder)
        {
            return Invalid("A link to send files is made on a folder.");
        }

        // Expired links stay for the retention, then the background cleanup deletes them (ADR 0047). They do not count here.
        if (await database.PublicLinks.CountAsync(link => link.OwnerId == grant.OwnerId && link.ExpiresAt > now, context.RequestAborted).ConfigureAwait(false) >= options.Value.MaximumLinksPerUser)
        {
            return TooManyLinks();
        }

        var (token, hash) = RandomToken.Create();
        var created = Describe(grant.OwnerId, grant.HomePathOf(relative), isFolder, hash, request, now, options.Value);
        created.PasswordHash = request.Password is { } password ? await hashing.RunAsync(() => Task.FromResult(hasher.HashPassword(created, password)), context.RequestAborted).ConfigureAwait(false) : null;

        // Held once the password is hashed, which may wait for its turn. The entry may have moved or gone until then.
        using var held = await follower.HoldAsync(grant.OwnerId, context.RequestAborted).ConfigureAwait(false);
        if (isFolder ? !Directory.Exists(grant.FullPath) : !File.Exists(grant.FullPath))
        {
            return NoSuchEntry();
        }

        database.PublicLinks.Add(created);
        await database.SaveChangesAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Created($"/api/links/{created.Id}", new LinkCreated(created.Id, token, created.ExpiresAt));
    }

    private static IResult NoSuchEntry() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "This file or folder does not exist.");

    private static PublicLink Describe(Guid ownerId, string homePath, bool isFolder, byte[] hash, LinkRequest request, DateTimeOffset now, PublicLinksOptions options) =>
        new()
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Path = homePath,
            IsFolder = isFolder,
            TokenHash = hash,
            CreatedAt = now,
            // Stored in UTC: dates are kept as numbers of the clock time they carry, so another offset would move the expiry.
            ExpiresAt = request.ExpiresAt.ToUniversalTime(),
            DownloadLimit = request.DownloadLimit,
            IsDrop = request.Drop,
            DropLimitBytes = request.Drop ? (long)(request.DropLimitMegabytes ?? options.MaximumDropMegabytes) * BytesPerMegabyte : null,
        };

    public static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database, TimeProvider clock)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var now = clock.GetUtcNow();
        var links = await database.PublicLinks.AsNoTracking()
            .Where(link => link.OwnerId == userId && link.ExpiresAt > now)
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        var suspended = await database.Lockdowns.AnyAsync(context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(links
            .OrderByDescending(link => link.CreatedAt)
            .Select(link => new LinkSummary(
                link.Id, link.Path, link.Path[(link.Path.LastIndexOf('/') + 1)..], link.IsFolder, link.CreatedAt, link.ExpiresAt, link.PasswordHash is not null, link.DownloadLimit, link.Downloads, link.IsDrop, link.DropLimitBytes, link.DroppedBytes, suspended))
            .ToList());
    }

    public static IResult Limits(IOptions<PublicLinksOptions> options)
    {
        var limits = options.Value;
        return TypedResults.Ok(new LinkLimits(
            (int)limits.DefaultLifetime.TotalDays, (int)limits.MaximumLifetime.TotalDays, limits.PasswordMinimumLength, limits.PasswordMaximumLength, limits.MaximumDownloadLimit, limits.MaximumDropMegabytes));
    }

    public static async Task<IResult> RevokeAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, TidholdDbContext database)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var removed = await database.PublicLinks.Where(link => link.Id == id && link.OwnerId == userId).ExecuteDeleteAsync(context.RequestAborted).ConfigureAwait(false);
        return removed == 1 ? TypedResults.NoContent() : NoSuchLink();
    }

    /// <summary>The refusal of an expiry that has passed or goes beyond the longest lifetime, for a new link and a moved expiry alike.</summary>
    public static IResult? ExpiryRefusal(DateTimeOffset expiresAt, PublicLinksOptions options, DateTimeOffset now) =>
        expiresAt <= now || expiresAt > now + options.MaximumLifetime
            ? Invalid($"The expiry must be in the future and at most {options.MaximumLifetime.TotalDays:0} days away.")
            : null;

    public static IResult TooManyLinks() => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "You have too many links. Revoke some first.");

    private static IResult? Check(LinkRequest request, PublicLinksOptions options, DateTimeOffset now, Func<string, bool> isLeaked)
    {
        if (ExpiryRefusal(request.ExpiresAt, options, now) is { } refusal)
        {
            return refusal;
        }

        if (request.Password is { } password && (password.Length < options.PasswordMinimumLength || password.Length > options.PasswordMaximumLength))
        {
            return Invalid($"The password must have between {options.PasswordMinimumLength} and {options.PasswordMaximumLength} characters.");
        }

        if (request.Password is { } chosen && isLeaked(chosen))
        {
            return Invalid("This password is in a list of leaked passwords. Choose another one.");
        }

        if (request.DownloadLimit is { } limit && (limit < 1 || limit > options.MaximumDownloadLimit))
        {
            return Invalid($"The download limit must be between 1 and {options.MaximumDownloadLimit}.");
        }

        if (request.Drop && request.DownloadLimit is not null)
        {
            return Invalid("A link to send files has no download limit.");
        }

        return request.DropLimitMegabytes is { } megabytes && (!request.Drop || megabytes < 1 || megabytes > options.MaximumDropMegabytes)
            ? Invalid($"The amount a link may receive must be between 1 and {options.MaximumDropMegabytes} MB, on a link to send files.")
            : null;
    }

    /// <summary>The answer for a link that does not exist and for a link of another account alike, so that neither is told apart.</summary>
    public static IResult NoSuchLink() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such link.");

    private static IResult Invalid(string title) => TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);
}
