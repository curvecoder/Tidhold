using System.Globalization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>Sign-in state, sign-in and sign-out; reachable without a session.</summary>
internal static class AuthEndpoints
{
    // One message for every failure, so the answer does not tell whether the account exists or is locked.
    public const string FailureDetail = "The user name or password is incorrect, or the account is temporarily locked.";

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").AllowAnonymous();
        auth.MapGet("/state", GetStateAsync);
        auth.MapPost("/sign-in", SignInAsync);
        auth.MapPost("/sign-out", SignOutAsync);

        return api;
    }

    private static async Task<Ok<SignInState>> GetStateAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        UserManager<TidholdUser> users,
        AccountProfileReader profiles)
    {
        var token = antiforgery.GetAndStoreTokens(context).RequestToken ?? string.Empty;
        var setupRequired = !await users.Users.AnyAsync(context.RequestAborted).ConfigureAwait(false);
        var user = context.User.Identity?.IsAuthenticated == true ? await profiles.ReadAsync(context.User).ConfigureAwait(false) : null;

        return TypedResults.Ok(new SignInState(token, setupRequired, user));
    }

    private static async Task<Results<Ok<SignInResponse>, ValidationProblem, ProblemHttpResult>> SignInAsync(
        HttpContext context,
        SignInRequest request,
        AccountInputLimits limits,
        PasswordSignInService signIn)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var outcome = await signIn.SignInAsync(context, request).ConfigureAwait(false);
        switch (outcome.Kind)
        {
            case SignInOutcomeKind.SignedIn:
                return TypedResults.Ok(new SignInResponse("signed-in"));
            case SignInOutcomeKind.SecondFactorRequired:
                return TypedResults.Ok(new SignInResponse("second-factor-required"));
            case SignInOutcomeKind.AddressLocked:
                context.Response.Headers.RetryAfter = ((long)Math.Ceiling(outcome.RetryAfter?.TotalSeconds ?? 0)).ToString(CultureInfo.InvariantCulture);
                return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many failed sign-ins from this address.");
            default:
                return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed", detail: FailureDetail);
        }
    }

    private static async Task<NoContent> SignOutAsync(SignInManager<TidholdUser> signIn)
    {
        await signIn.SignOutAsync().ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
