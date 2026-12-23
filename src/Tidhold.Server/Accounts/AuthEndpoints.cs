using System.Globalization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Accounts;

/// <summary>Sign-in state, the steps of a sign-in and sign-out. Reachable without a session.</summary>
internal static class AuthEndpoints
{
    // One message for every failure, so the answer does not tell whether the account exists or is locked.
    public const string FailureDetail = "The user name or password is incorrect, or the account is temporarily locked.";
    private const string CodeFailureDetail = "The code is incorrect, or the account is temporarily locked.";
    private const string PasskeyFailureDetail = "This passkey is not registered on this server.";

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").AllowAnonymous();
        auth.MapGet("/state", GetStateAsync).WithMetadata(Network.AntiforgeryTokenRoute.Instance);
        auth.MapPost("/sign-in", SignInAsync);
        auth.MapPost("/sign-in/second-factor", SecondFactorAsync);
        auth.MapPost("/sign-in/recovery-code", RecoveryCodeAsync);
        auth.MapPost("/passkey/options", PasskeyOptionsAsync);
        auth.MapPost("/passkey/sign-in", PasskeySignInAsync);
        auth.MapPost("/sign-out", SignOutAsync);

        return api;
    }

    private static async Task<Ok<SignInState>> GetStateAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        UserManager<TidholdUser> users,
        AccountProfileReader profiles,
        EnabledModules modules)
    {
        var token = antiforgery.GetAndStoreTokens(context).RequestToken ?? string.Empty;
        var setupRequired = !await users.Users.AnyAsync(context.RequestAborted).ConfigureAwait(false);
        var user = context.User.Identity?.IsAuthenticated == true ? await profiles.ReadAsync(context.User).ConfigureAwait(false) : null;

        return TypedResults.Ok(new SignInState(token, setupRequired, user, user is null ? [] : modules.List()));
    }

    private static async Task<IResult> SignInAsync(HttpContext context, SignInRequest request, AccountInputLimits limits, PasswordSignInService signIn) =>
        limits.Check(request) is { } tooLong
            ? TypedResults.ValidationProblem(tooLong)
            : ToResponse(context, await signIn.SignInAsync(context, request).ConfigureAwait(false), FailureDetail);

    private static async Task<IResult> SecondFactorAsync(
        HttpContext context,
        SecondFactorSignInRequest request,
        SecondFactorSignInService signIn) =>
        AccountInputLimits.Check(request) is { } tooLong
            ? TypedResults.ValidationProblem(tooLong)
            : ToResponse(context, await signIn.AuthenticatorCodeAsync(context, request).ConfigureAwait(false), CodeFailureDetail);

    private static async Task<IResult> RecoveryCodeAsync(
        HttpContext context,
        RecoveryCodeSignInRequest request,
        SecondFactorSignInService signIn) =>
        AccountInputLimits.Check(request) is { } tooLong
            ? TypedResults.ValidationProblem(tooLong)
            : ToResponse(context, await signIn.RecoveryCodeAsync(context, request).ConfigureAwait(false), CodeFailureDetail);

    // No user name: the browser offers the passkeys it holds for this site, so nobody can probe which accounts have one.
    private static async Task<ContentHttpResult> PasskeyOptionsAsync(SignInManager<TidholdUser> signIn) =>
        TypedResults.Content(await signIn.MakePasskeyRequestOptionsAsync(user: null).ConfigureAwait(false), "application/json");

    private static async Task<IResult> PasskeySignInAsync(HttpContext context, PasskeySignInRequest request, PasskeySignInService signIn) =>
        AccountInputLimits.Check(request) is { } empty
            ? TypedResults.ValidationProblem(empty)
            : ToResponse(context, await signIn.SignInAsync(context, request).ConfigureAwait(false), PasskeyFailureDetail);

    private static async Task<NoContent> SignOutAsync(SignInManager<TidholdUser> signIn)
    {
        await signIn.SignOutAsync().ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static IResult ToResponse(HttpContext context, SignInOutcome outcome, string failureDetail)
    {
        switch (outcome.Kind)
        {
            case SignInOutcomeKind.SignedIn:
                return TypedResults.Ok(new SignInResponse("signed-in"));
            case SignInOutcomeKind.SecondFactorRequired:
                return TypedResults.Ok(new SignInResponse("second-factor-required"));
            case SignInOutcomeKind.AddressLocked:
                context.Response.Headers.RetryAfter = ((long)Math.Ceiling(outcome.RetryAfter?.TotalSeconds ?? 0)).ToString(CultureInfo.InvariantCulture);
                return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many failed sign-ins from this address.");
            case SignInOutcomeKind.Closed:
                return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Server closed", detail: LockdownState.ClosedDetail);
            case SignInOutcomeKind.Expired:
                return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in expired", detail: "Enter your user name and password again.");
            default:
                return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed", detail: failureDetail);
        }
    }
}
