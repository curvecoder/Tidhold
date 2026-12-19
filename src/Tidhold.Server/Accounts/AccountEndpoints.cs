using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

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

        return api;
    }

    private static async Task<Results<Ok<AccountProfile>, UnauthorizedHttpResult>> GetProfileAsync(HttpContext context, AccountProfileReader profiles) =>
        await profiles.ReadAsync(context.User).ConfigureAwait(false) is { } profile ? TypedResults.Ok(profile) : TypedResults.Unauthorized();

    private static async Task<Results<NoContent, ValidationProblem, UnauthorizedHttpResult, ProblemHttpResult>> ChangePasswordAsync(
        HttpContext context,
        ChangePasswordRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        PasswordSignInService passwords)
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
        switch (check.Kind)
        {
            case SignInOutcomeKind.AddressLocked:
                return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many failed attempts from this address.");
            case SignInOutcomeKind.Failed:
                var mismatch = new IdentityErrorDescriber().PasswordMismatch();
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { [mismatch.Code] = [mismatch.Description] });
        }

        user = await users.GetUserAsync(context.User).ConfigureAwait(false) ?? user;
        var changed = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword).ConfigureAwait(false);
        if (!changed.Succeeded)
        {
            return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(changed));
        }

        // The change renewed the security stamp, which ends the other sessions; this one gets a cookie with the new stamp.
        await signIn.RefreshSignInAsync(user).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, UnauthorizedHttpResult>> SignOutEverywhereAsync(
        HttpContext context,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        await users.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        await signIn.SignOutAsync().ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
