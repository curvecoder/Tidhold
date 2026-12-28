using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>The search users run to find people and groups to share with. The full list stays with administrators (ADR 0009).</summary>
internal static class DirectoryEndpoints
{
    /// <summary>The people and groups the caller may choose from without a search (ADR 0072).</summary>
    public static async Task<IResult> PeopleAsync(HttpContext context, UserManager<TidholdUser> users, Chat.ChatDirectory directory) =>
        ShareEndpoints.CallerOf(context, users) is { } callerId
            ? TypedResults.Ok(await directory.ListForSharingAsync(callerId, context.RequestAborted).ConfigureAwait(false))
            : TypedResults.Unauthorized();

    public static async Task<IResult> SearchAsync(
        HttpContext context, string? query, UserManager<TidholdUser> users, TidholdDbContext database, DirectorySearchLimiter limiter, IOptions<SharesOptions> options)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } callerId)
        {
            return TypedResults.Unauthorized();
        }

        if (!limiter.TryTake(callerId))
        {
            context.Response.Headers.RetryAfter = ((long)Math.Ceiling(options.Value.DirectorySearchWindow.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return TypedResults.Problem("Wait a moment before searching again.", statusCode: StatusCodes.Status429TooManyRequests, title: "Too many searches.");
        }

        var limits = options.Value;
        var text = query?.Trim() ?? string.Empty;
        if (text.Length < limits.DirectoryQueryMinimumLength || text.Length > limits.DirectoryQueryMaximumLength)
        {
            return TypedResults.Problem(
                $"Type between {limits.DirectoryQueryMinimumLength} and {limits.DirectoryQueryMaximumLength} characters.",
                statusCode: StatusCodes.Status400BadRequest,
                title: "The search is too short or too long.");
        }

        // A sign-in name matches only whole, and a display name only by its start, so that walking short searches does not list
        // the accounts of the instance (ADR 0009). LIKE compares without regard to case in SQLite. Its wildcards are escaped
        // so that they match themselves.
        var upper = text.ToUpperInvariant();
        var pattern = $"{text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal)}%";
        var found = await database.Users.AsNoTracking()
            .Where(user => user.Id != callerId && !user.IsDisabled && !user.IsServiceAccount
                && (user.NormalizedUserName == upper || EF.Functions.Like(user.DisplayName, pattern, @"\")))
            .OrderBy(user => user.DisplayName)
            .Take(limits.DirectoryMaximumResults)
            .Select(user => new DirectoryUser(user.Id, user.DisplayName))
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        var groups = await database.Groups.AsNoTracking()
            .Where(group => group.NormalizedName.Contains(upper) && group.Members.Any(member => member.UserId == callerId))
            .OrderBy(group => group.Name)
            .Take(limits.DirectoryMaximumResults)
            .Select(group => new DirectoryGroup(group.Id, group.Name))
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        return TypedResults.Ok(new DirectoryResult(found, groups));
    }
}
