using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Api;
using Tidhold.Server.Data;
using Tidhold.Server.Dav;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Accounts;

/// <summary>What a signed-in user can do with their own account.</summary>
internal static class AccountEndpoints
{
    public static RouteGroupBuilder MapAccountEndpoints(this RouteGroupBuilder api)
    {
        var account = api.MapGroup("/account").RequireAuthorization();
        account.MapGet(string.Empty, GetProfileAsync);
        account.MapPost("/password", ChangePasswordAsync);
        account.MapPost("/sign-out-everywhere", SignOutEverywhereAsync);
        account.MapPut("/language", SetLanguageAsync);

        return api;
    }

    private static async Task<Results<Ok<AccountProfile>, UnauthorizedHttpResult>> GetProfileAsync(HttpContext context, AccountProfileReader profiles) =>
        await profiles.ReadAsync(context.User).ConfigureAwait(false) is { } profile ? TypedResults.Ok(profile) : TypedResults.Unauthorized();

    private static async Task<IResult> SetLanguageAsync(HttpContext context, LanguageRequest request, UserManager<TidholdUser> users)
    {
        string? language = null;
        if (!string.IsNullOrEmpty(request.Language))
        {
            if (!LanguageTag.TryParse(request.Language, out var tag))
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["language"] = ["A language tag such as en, fr or pt-BR is expected."],
                });
            }

            language = tag.Value;
        }

        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        user.Language = language;
        var updated = await users.UpdateAsync(user).ConfigureAwait(false);
        return updated.Succeeded ? TypedResults.NoContent() : TypedResults.ValidationProblem(IdentityErrors.ToDictionary(updated));
    }

    private static async Task<IResult> ChangePasswordAsync(
        HttpContext context,
        ChangePasswordRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        PasswordSignInService passwords,
        PasswordHashingGate hashing,
        ApiTokenStore apiTokens,
        AppPasswordStore appPasswords)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user?.UserName is not { } userName)
        {
            return TypedResults.Unauthorized();
        }

        // Checked like a sign-in, with the same lockouts, so a stolen session cannot be used to guess the current password.
        var check = await passwords.CheckCurrentPasswordAsync(context, userName, request.CurrentPassword).ConfigureAwait(false);
        if (CurrentPasswordCheck.Refusal(check) is { } refusal)
        {
            return refusal;
        }

        user = await users.GetUserAsync(context.User).ConfigureAwait(false) ?? user;
        var changed = await hashing.RunAsync(() => users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword), context.RequestAborted).ConfigureAwait(false);
        if (!changed.Succeeded)
        {
            return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(changed));
        }

        // Someone who learned the old password could have made a token or an app password with it, and these outlive the
        // sessions the new security stamp ends (ADR 0027, ADR 0041). This session gets a cookie with the new stamp.
        await apiTokens.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);
        await appPasswords.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);
        await signIn.RefreshSignInAsync(user).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult, ProblemHttpResult>> SignOutEverywhereAsync(
        HttpContext context,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        ApiTokenStore apiTokens,
        AppPasswordStore appPasswords,
        SessionRevocations revocations,
        TimeProvider time)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        // Signing out everywhere is what someone does when they fear an intrusion. A new security stamp alone ends the other
        // sessions only at their next check, minutes later: marking the moment makes each of them checked at its next request,
        // as the lockdown does (ADR 0040).
        var now = time.GetUtcNow();
        user.SessionsRevokedAt = now;
        if (!(await users.UpdateSecurityStampAsync(user).ConfigureAwait(false)).Succeeded)
        {
            // Another request changed the account at the same moment. Saying "done" while the other sessions live on is the worst
            // answer to someone who fears an intrusion.
            return TypedResults.Problem("The other sessions could not be ended. Try again.", statusCode: StatusCodes.Status409Conflict);
        }

        revocations.Record(now);

        // The app passwords and API tokens end too (ADR 0027, ADR 0041).
        await appPasswords.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);
        await apiTokens.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);
        await signIn.SignOutAsync().ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
