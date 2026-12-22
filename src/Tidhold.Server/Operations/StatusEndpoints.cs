using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Access;
using Tidhold.Server.Accounts;
using Tidhold.Server.Api;
using Tidhold.Server.Data;

namespace Tidhold.Server.Operations;

/// <summary><c>GET /api/v1/status</c>, read by monitoring such as Home Assistant with a monitoring token (ADR 0041).</summary>
internal static class StatusEndpoints
{
    public static IEndpointRouteBuilder MapStatusEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/status", ReadAsync).RequireAuthorization().RequireScope(ApiScopes.StatusRead).Produces<ServerStatus>();
        return endpoints;
    }

    // The health of the server is administration information: it answers an administrator only, from the networks of the
    // administration. The role is read from the database, so revoking it closes a monitoring token at once.
    private static async Task<IResult> ReadAsync(HttpContext context, UserManager<TidholdUser> users, AllowedNetworkLists networks, StatusReader reader)
    {
        if (!(await networks.AdministrationAsync(context.RequestAborted).ConfigureAwait(false)).Allows(context.Connection.RemoteIpAddress))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "Administration is not available from this network.");
        }

        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null || user.IsDisabled || !await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "The status of the server is for administrators.");
        }

        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(await reader.ReadAsync(context.RequestAborted).ConfigureAwait(false));
    }
}
