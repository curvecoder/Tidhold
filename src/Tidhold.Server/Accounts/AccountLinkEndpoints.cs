using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;
using Tidhold.Server.Passwords;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>
/// The page opened from an invitation, password reset or administrator recovery link: show who it is for, then set the password.
/// </summary>
internal static class AccountLinkEndpoints
{
    private const string UnknownLinkDetail = "This link is unknown, already used or expired. Ask the administrator for a new one.";

    public static RouteGroupBuilder MapAccountLinkEndpoints(this RouteGroupBuilder api)
    {
        var link = api.MapGroup("/auth/link").AllowAnonymous();
        link.MapPost(string.Empty, OpenAsync);
        link.MapPost("/password", SetPasswordAsync);

        return api;
    }

    private static async Task<IResult> OpenAsync(
        HttpContext context,
        AccountLinkRequest request,
        AccountLinkService links,
        UserManager<TidholdUser> users,
        ClientFailureRecorder failures)
    {
        if (AccountInputLimits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var (link, refusal) = await FindAsync(context, request.Token, links, failures).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var user = await users.FindByIdAsync(link.UserId.ToString()).ConfigureAwait(false);
        return user is null || user.IsDisabled
            ? UnknownLink()
            : TypedResults.Ok(new AccountLinkDetails(PurposeName(link.Purpose), user.UserName ?? string.Empty, user.DisplayName, link.ExpiresAt));
    }

    private static async Task<IResult> SetPasswordAsync(
        HttpContext context,
        AccountLinkPasswordRequest request,
        AccountInputLimits limits,
        AccountLinkService links,
        UserManager<TidholdUser> users,
        AccountLockout lockout,
        ClientFailureRecorder failures,
        TidholdDbContext database,
        AdministratorRecoveryNotice recoveries,
        PasswordHashingGate hashing)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var (link, refusal) = await FindAsync(context, request.Token, links, failures).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (await users.FindByIdAsync(link.UserId.ToString()).ConfigureAwait(false) is not { IsDisabled: false } user)
        {
            return UnknownLink();
        }

        // Checked before the link is spent, so a refused password leaves the link usable for another try.
        if (await ValidatePasswordAsync(users, user, request.NewPassword).ConfigureAwait(false) is { } invalid)
        {
            return invalid;
        }

        var changed = await hashing.RunAsync(
            () => ConsumeAndResetAsync(link, user, request.NewPassword, links, users, database, context.RequestAborted),
            context.RequestAborted).ConfigureAwait(false);
        if (changed is null)
        {
            return UnknownLink();
        }

        if (!changed.Succeeded)
        {
            return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(changed));
        }

        // The owner proved who they are without the old password, so guesses against it no longer keep them out.
        await lockout.LiftAsync(user).ConfigureAwait(false);
        if (link.Purpose == AccountLinkPurpose.AdministratorRecovery)
        {
            await recoveries.RecordUsedAsync(context, user).ConfigureAwait(false);
        }

        return TypedResults.NoContent();
    }

    private static async Task<(AccountLink Link, IResult? Refusal)> FindAsync(
        HttpContext context,
        string token,
        AccountLinkService links,
        ClientFailureRecorder failures)
    {
        var none = new AccountLink { TokenHash = [] };
        if (failures.RetryAfter(context) is not null)
        {
            failures.RecordBlocked(context);
            return (none, TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many failed attempts from this address."));
        }

        if (await links.FindAsync(token, context.RequestAborted).ConfigureAwait(false) is { } link)
        {
            return (link, null);
        }

        failures.RecordFailure(context, SecurityEventKind.LinkTokenRejected);
        return (none, UnknownLink());
    }

    // One transaction: the link is spent only if the password really changed, and only one of two parallel uses wins.
    // The reset token is made and used at once: the link is the proof, Identity's token only carries the change, which also
    // renews the security stamp and so ends every other session of the account. Null when another request used the link.
    private static async Task<IdentityResult?> ConsumeAndResetAsync(
        AccountLink link,
        TidholdUser user,
        string newPassword,
        AccountLinkService links,
        UserManager<TidholdUser> users,
        TidholdDbContext database,
        CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (!await links.ConsumeAsync(link, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            var resetToken = await users.GeneratePasswordResetTokenAsync(user).ConfigureAwait(false);
            var changed = await users.ResetPasswordAsync(user, resetToken, newPassword).ConfigureAwait(false);
            if (changed.Succeeded)
            {
                // A reset means the password may have leaked: the app passwords and API tokens made with it end too (ADR 0027, ADR 0041).
                await database.AppPasswords.Where(password => password.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                await database.ApiTokens.Where(token => token.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return changed;
        }
    }

    private static async Task<IResult?> ValidatePasswordAsync(UserManager<TidholdUser> users, TidholdUser user, string password)
    {
        var errors = new List<IdentityError>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, password).ConfigureAwait(false);
            errors.AddRange(result.Errors);
        }

        return errors.Count == 0 ? null : TypedResults.ValidationProblem(IdentityErrors.ToDictionary(IdentityResult.Failed([.. errors])));
    }

    private static string PurposeName(AccountLinkPurpose purpose) => purpose switch
    {
        AccountLinkPurpose.Invitation => "invitation",
        AccountLinkPurpose.AdministratorRecovery => "administrator-recovery",
        _ => "password-reset",
    };

    private static ProblemHttpResult UnknownLink() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: UnknownLinkDetail);
}
