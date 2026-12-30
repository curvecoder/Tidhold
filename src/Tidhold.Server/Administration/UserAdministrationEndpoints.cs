using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Administration;

/// <summary>Accounts as an administrator manages them: list, invite, reset link, disable, administrator role, second factors, deletion.</summary>
internal static class UserAdministrationEndpoints
{
    public static RouteGroupBuilder MapUserAdministrationEndpoints(this RouteGroupBuilder administration)
    {
        var users = administration.MapGroup("/users");
        users.MapGet(string.Empty, ListAsync);
        users.MapPost(string.Empty, CreateAsync).AddEndpointFilter((invocation, next) =>
            invocation.Arguments.OfType<CreateUserRequest>().Any(request => request.IsAdministrator) ? AskPasswordAgainAsync(invocation, next) : next(invocation));
        users.MapPost("/{id:guid}/reset-link", IssueResetLinkAsync).AddEndpointFilter(AskPasswordAgainAsync);
        users.MapPost("/{id:guid}/disable", (HttpContext context, Guid id, UserAccountChanges changes) => changes.DisableAsync(context, id));
        users.MapPost("/{id:guid}/enable", (HttpContext context, Guid id, UserAccountChanges changes) => changes.EnableAsync(context, id));
        users.MapPost("/{id:guid}/administrator/grant", (HttpContext context, Guid id, UserAccountChanges changes) => changes.GrantAdministratorAsync(context, id)).AddEndpointFilter(AskPasswordAgainAsync);
        users.MapPost("/{id:guid}/administrator/revoke", (HttpContext context, Guid id, UserAccountChanges changes) => changes.RevokeAdministratorAsync(context, id));
        users.MapPost("/{id:guid}/second-factors/reset", (HttpContext context, Guid id, UserAccountChanges changes) => changes.ResetSecondFactorsAsync(context, id)).AddEndpointFilter(AskPasswordAgainAsync);
        users.MapPut("/{id:guid}/quota", (HttpContext context, Guid id, QuotaRequest request, UserAccountChanges changes) => changes.SetQuotaAsync(context, id, request));
        users.MapPut("/{id:guid}/request-limit", (HttpContext context, Guid id, RequestLimitRequest request, UserAccountChanges changes) => changes.SetRequestLimitAsync(context, id, request));
        users.MapDelete("/{id:guid}", async (HttpContext context, Guid id, AccountDeletionService deletion, FileLockStore locks) =>
        {
            var result = await deletion.DeleteAsync(context, id).ConfigureAwait(false);
            if (result is NoContent)
            {
                locks.ForgetInSharesOfOthers(id);
            }

            return result;
        }).AddEndpointFilter(AskPasswordAgainAsync);

        var deleted = administration.MapGroup("/deleted-accounts");
        deleted.MapGet(string.Empty, (HttpContext context, AccountDeletionService deletion) => deletion.ListAsync(context.RequestAborted));
        deleted.MapDelete("/{id:guid}", (HttpContext context, Guid id, AccountDeletionService deletion) => deletion.RemoveFilesAsync(id, context.RequestAborted)).AddEndpointFilter(AskPasswordAgainAsync);

        return administration;
    }

    // Each of these gives the rights of an administrator, a way into an account that exists, or removes someone's files: a stolen
    // session must not be enough (ADR 0037, ADR 0068).
    private static ValueTask<object?> AskPasswordAgainAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        return context.RequestServices.GetRequiredService<SensitiveChangeCheck>().Refusal(context) is { } refusal ? ValueTask.FromResult<object?>(refusal) : next(invocation);
    }

    private static async Task<IResult> ListAsync(HttpContext context, UserSummaryReader summaries) =>
        TypedResults.Ok(await summaries.ReadAllAsync(context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> CreateAsync(
        HttpContext context,
        CreateUserRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        AccountLinkService links,
        UserSummaryReader summaries,
        TidholdDbContext database)
    {
        if (limits.Check(request.UserName, request.DisplayName) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var (user, result, link) = await CreateInvitedAccountAsync(users, links, database, request, context.RequestAborted).ConfigureAwait(false);
        if (link is null)
        {
            return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(result));
        }

        var summary = await summaries.ReadAsync(user, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Created($"/api/admin/users/{user.Id}", new CreatedUser(summary, link));
    }

    // One transaction: an account without its invitation link, or without the role asked for, would be left half made.
    private static async Task<(TidholdUser User, IdentityResult Result, IssuedAccountLink? Link)> CreateInvitedAccountAsync(
        UserManager<TidholdUser> users,
        AccountLinkService links,
        TidholdDbContext database,
        CreateUserRequest request,
        CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var user = new TidholdUser { UserName = request.UserName, DisplayName = request.DisplayName };
            var result = await users.CreateAsync(user).ConfigureAwait(false);
            if (result.Succeeded && request.IsAdministrator)
            {
                result = await users.AddToRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false);
            }

            if (!result.Succeeded)
            {
                return (user, result, null);
            }

            var link = await links.IssueAsync(user.Id, AccountLinkPurpose.Invitation, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return (user, result, link);
        }
    }

    private static async Task<IResult> IssueResetLinkAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, AccountLinkService links)
    {
        if (await users.FindByIdAsync(id.ToString()).ConfigureAwait(false) is not { } user)
        {
            return TypedResults.NotFound();
        }

        // A password would let the program's account sign in to the interface, which it must never do (ADR 0041).
        if (user.IsServiceAccount)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "A service account has no password.");
        }

        // A stolen administrator session must not turn into the account itself: a link to reset one's own password would
        // replace the owner's password without the current one, which the account screen requires.
        if (string.Equals(users.GetUserId(context.User), id.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Change your own password from your account screen.");
        }

        var purpose = AccountLinkPurpose.PasswordReset;
        return TypedResults.Ok(await links.IssueAsync(id, purpose, context.RequestAborted).ConfigureAwait(false));
    }
}
