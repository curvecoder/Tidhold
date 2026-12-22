using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Api;
using Tidhold.Server.Data;

namespace Tidhold.Server.Groups;

/// <summary>Settings of the groups and the route that lists a user's own groups.</summary>
internal static class GroupRegistration
{
    public static IServiceCollection AddTidholdGroups(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = GroupOptions.SectionName;
        services.AddOptions<GroupOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.NameMaximumLength is >= 1 and <= 256, $"The setting {section}:NameMaximumLength must be between 1 and 256.")
            .ValidateOnStart();
        return services;
    }

    public static IEndpointRouteBuilder MapTidholdGroups(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/account/groups", ListOwnAsync).RequireAuthorization().CookieOnly();
        return endpoints;
    }

    private static async Task<IResult> ListOwnAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var groups = await database.GroupMembers.AsNoTracking()
            .Where(member => member.UserId == userId)
            .Join(database.Groups, member => member.GroupId, group => group.Id, (_, group) => group)
            .OrderBy(group => group.NormalizedName)
            .Select(group => new MemberGroup(group.Id, group.Name))
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        return TypedResults.Ok(groups);
    }
}
