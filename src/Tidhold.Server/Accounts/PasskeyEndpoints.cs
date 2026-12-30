using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>Passkeys of the signed-in user: register one from the browser, remove one.</summary>
internal static class PasskeyEndpoints
{
    public static RouteGroupBuilder MapPasskeyEndpoints(this RouteGroupBuilder api)
    {
        var passkeys = api.MapGroup("/account/passkeys").RequireAuthorization();
        passkeys.MapPost("/options", CreationOptionsAsync);
        passkeys.MapPost(string.Empty, RegisterAsync);
        passkeys.MapPost("/{id}/remove", RemoveAsync);

        return api;
    }

    private static async Task<IResult> CreationOptionsAsync(HttpContext context, SignInManager<TidholdUser> signIn, SecondFactorChangeGuard guard)
    {
        // Asked before the browser makes the passkey: a refusal afterwards would leave one on the device that opens nothing.
        var (user, refusal) = await guard.AuthorizeFactorChangeAsync(context, currentPassword: null).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        var entity = new PasskeyUserEntity
        {
            Id = user.Id.ToString("D", CultureInfo.InvariantCulture),
            Name = user.UserName ?? string.Empty,
            DisplayName = user.DisplayName,
        };
        return TypedResults.Content(await signIn.MakePasskeyCreationOptionsAsync(entity).ConfigureAwait(false), "application/json");
    }

    private static async Task<IResult> RegisterAsync(
        HttpContext context,
        PasskeyRegistrationRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        SecondFactorChangeGuard guard,
        IOptions<PasskeyOptions> options)
    {
        if (limits.Check(request) is { } invalid)
        {
            return TypedResults.ValidationProblem(invalid);
        }

        var (user, refusal) = await guard.AuthorizeFactorChangeAsync(context, request.CurrentPassword).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if ((await users.GetPasskeysAsync(user).ConfigureAwait(false)).Count >= options.Value.MaximumPerUser)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "This account has as many passkeys as allowed. Remove one first.");
        }

        PasskeyAttestationResult? attestation;
        try
        {
            attestation = await signIn.PerformPasskeyAttestationAsync(request.Credential).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // Identity throws this when no registration was started in this browser (no options asked, or their state
            // expired), and offers no way to check first. For the client it is a passkey that could not be verified.
            attestation = null;
        }

        // The options were made for the signed-in user. A credential made for another account is refused.
        if (attestation is null || !attestation.Succeeded || !string.Equals(attestation.UserEntity.Id, user.Id.ToString("D", CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["credential"] = ["The passkey could not be verified. Start again from this page."],
            });
        }

        attestation.Passkey.Name = request.Name.Trim();
        var added = await users.AddOrUpdatePasskeyAsync(user, attestation.Passkey).ConfigureAwait(false);
        if (!added.Succeeded)
        {
            return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(added));
        }

        // The password and the new passkey were both just proved: this session counts as two factors.
        await SessionRenewal.SignInAgainAsync(context, signIn, user, secondFactorUsed: true).ConfigureAwait(false);
        return TypedResults.Created($"/api/account/passkeys/{PasskeyIds.Format(attestation.Passkey.CredentialId)}");
    }

    // Asks for the owner again like every other change of a second factor: a session left open must not remove the owner's passkeys.
    private static async Task<IResult> RemoveAsync(
        HttpContext context,
        string id,
        CurrentPasswordRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        SecondFactorChangeGuard guard)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var (user, refusal) = await guard.AuthorizeFactorChangeAsync(context, request.CurrentPassword).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        // Looked up among this user's passkeys only, so another account's passkey answers like one that does not exist.
        if (PasskeyIds.Parse(id) is not { } credentialId || await users.GetPasskeyAsync(user, credentialId).ConfigureAwait(false) is null)
        {
            return TypedResults.NotFound();
        }

        var removed = await users.RemovePasskeyAsync(user, credentialId).ConfigureAwait(false);
        if (!removed.Succeeded)
        {
            return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(removed));
        }

        // The device may be lost: a session it opened must not outlive it. This session gets a cookie with the new stamp.
        if (!(await users.UpdateSecurityStampAsync(user).ConfigureAwait(false)).Succeeded)
        {
            return TypedResults.Problem(
                "The passkey is removed, but the other sessions could not be ended. Sign out everywhere.", statusCode: StatusCodes.Status409Conflict);
        }

        // Without any factor left, the session no longer counts as two factors, as after turning the authenticator app off.
        if (!user.TwoFactorEnabled && (await users.GetPasskeysAsync(user).ConfigureAwait(false)).Count == 0)
        {
            await SessionRenewal.SignInAgainAsync(context, signIn, user, secondFactorUsed: false).ConfigureAwait(false);
            return TypedResults.NoContent();
        }

        await SessionRenewal.RefreshAsync(context, signIn, user).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
