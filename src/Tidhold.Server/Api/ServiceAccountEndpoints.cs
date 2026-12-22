using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Administration;
using Tidhold.Server.Data;

namespace Tidhold.Server.Api;

/// <summary>
/// Service accounts and the API tokens of every account, as administrators manage them (ADR 0041). Administrators see how
/// many tokens an account holds and revoke them, and give tokens to service accounts, which have no password to type.
/// </summary>
internal static class ServiceAccountEndpoints
{
    // The sign-in name of a service account is never typed by anyone. A random suffix keeps it unique whatever the display name.
    private const string UserNamePrefix = "service-";
    private const int UserNameRandomBytes = 6;

    public static RouteGroupBuilder MapServiceAccountEndpoints(this RouteGroupBuilder administration)
    {
        administration.MapPost("/service-accounts", CreateAsync);
        var tokens = administration.MapGroup("/users/{id:guid}/api-tokens");
        tokens.MapGet(string.Empty, ListAsync);
        tokens.MapPost(string.Empty, CreateTokenAsync);
        tokens.MapDelete(string.Empty, RevokeAllAsync);
        tokens.MapDelete("/{tokenId:guid}", RevokeAsync);
        return administration;
    }

    private static async Task<IResult> CreateAsync(
        HttpContext context, CreateServiceAccountRequest request, IOptions<AccountOptions> accounts, UserManager<TidholdUser> users, UserSummaryReader summaries)
    {
        var displayName = request.DisplayName.Trim();
        if (displayName.Length == 0 || displayName.Length > accounts.Value.DisplayNameMaximumLength)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["displayName"] = [$"Give a name of 1 to {accounts.Value.DisplayNameMaximumLength} characters."],
            });
        }

        // No password and no invitation link: Identity refuses every sign-in of an account without a password hash, and no
        // link ever gives it one.
        var user = new TidholdUser
        {
            UserName = UserNamePrefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(UserNameRandomBytes)),
            DisplayName = displayName,
            IsServiceAccount = true,
            HidesPresence = true,
        };
        var created = await users.CreateAsync(user).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            return TypedResults.ValidationProblem(IdentityErrors.ToDictionary(created));
        }

        return TypedResults.Created($"/api/admin/users/{user.Id}", await summaries.ReadAsync(user, context.RequestAborted).ConfigureAwait(false));
    }

    private static async Task<IResult> ListAsync(Guid id, HttpContext context, UserManager<TidholdUser> users, ApiTokenStore store) =>
        await users.FindByIdAsync(id.ToString()).ConfigureAwait(false) is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(await store.ListAsync(id, context.RequestAborted).ConfigureAwait(false));

    private static async Task<IResult> CreateTokenAsync(
        Guid id,
        HttpContext context,
        CreateServiceTokenRequest request,
        UserManager<TidholdUser> users,
        ApiTokenRequestValidator validator,
        ApiTokenStore store,
        IOptions<ApiTokenOptions> options)
    {
        var user = await users.FindByIdAsync(id.ToString()).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.NotFound();
        }

        // A person makes their own tokens, after typing their password: an administrator must not hold a key to their files.
        if (!user.IsServiceAccount)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Only a service account gets its tokens from the administration.");
        }

        var (specification, invalid) = validator.Check(request.Name, request.Scopes, request.ExpiresInDays, request.Networks, ApiScopeNames.ServiceAccountScopes);
        if (invalid is not null || specification is null)
        {
            return invalid ?? TypedResults.BadRequest();
        }

        return await ApiTokenEndpoints.CreatedAsync(context, store, user.Id, specification, options.Value).ConfigureAwait(false);
    }

    private static async Task<IResult> RevokeAllAsync(Guid id, HttpContext context, UserManager<TidholdUser> users, ApiTokenStore store) =>
        await users.FindByIdAsync(id.ToString()).ConfigureAwait(false) is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(new RevokedApiTokens(await store.RevokeAllAsync(id, context.RequestAborted).ConfigureAwait(false)));

    private static async Task<IResult> RevokeAsync(Guid id, Guid tokenId, HttpContext context, ApiTokenStore store) =>
        await store.RevokeAsync(id, tokenId, context.RequestAborted).ConfigureAwait(false) ? TypedResults.NoContent() : TypedResults.NotFound();
}

/// <summary>A service account to create: only the name people see in the chat, such as "Home Assistant".</summary>
internal sealed record CreateServiceAccountRequest(string DisplayName);
