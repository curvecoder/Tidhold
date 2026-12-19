using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Administration;

/// <summary>
/// Lets a request into administration only from an allowed network, for an administrator whose session was opened with two
/// factors (ADR 0006). The role is read from the database, so revoking it takes effect at the next request.
/// </summary>
internal sealed class AdministrationAccess(AdministrationNetworks networks, UserManager<TidholdUser> users) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!networks.Allows(http.Connection.RemoteIpAddress))
        {
            return Forbidden("Administration is not available from this network.");
        }

        var user = await users.GetUserAsync(http.User).ConfigureAwait(false);
        if (user is null || user.IsDisabled || !await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false))
        {
            return Forbidden("Administration is for administrators.");
        }

        if (!AccountClaims.HasSecondFactor(http.User))
        {
            return Forbidden("Sign in with a second factor (authenticator app or passkey) to use administration.");
        }

        return await next(context).ConfigureAwait(false);
    }

    private static IResult Forbidden(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: detail);
}
