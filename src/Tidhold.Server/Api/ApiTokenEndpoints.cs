using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Api;

/// <summary>The API tokens of the signed-in account, from the account screen (ADR 0041). A token never manages tokens.</summary>
internal static class ApiTokenEndpoints
{
    public const string Path = "/api/account/api-tokens";

    public static IEndpointRouteBuilder MapApiTokenEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var tokens = endpoints.MapGroup(Path)
            .RequireAuthorization()
            .CookieOnly()
            .WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider));
        tokens.MapGet(string.Empty, ListAsync);
        tokens.MapPost(string.Empty, CreateAsync);
        tokens.MapDelete("/{id:guid}", RevokeAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, ApiTokenStore store) =>
        Guid.TryParse(users.GetUserId(context.User), out var userId)
            ? TypedResults.Ok(await store.ListAsync(userId, context.RequestAborted).ConfigureAwait(false))
            : TypedResults.Unauthorized();

    private static async Task<IResult> CreateAsync(
        HttpContext context,
        CreateApiTokenRequest request,
        SecondFactorChangeGuard guard,
        AccountInputLimits limits,
        ApiTokenRequestValidator validator,
        ApiTokenStore store,
        UserManager<TidholdUser> users,
        IOptions<ApiTokenOptions> options)
    {
        var (specification, invalid) = validator.Check(request.Name, request.Scopes, request.ExpiresInDays, request.Networks, ~ApiScopes.None);
        if (invalid is not null || specification is null)
        {
            return invalid ?? TypedResults.BadRequest();
        }

        if (limits.Check(new CurrentPasswordRequest(request.CurrentPassword)) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        // The password is asked again, and a session opened with two factors when the account has them: a token lasts
        // until it ends or is revoked, so a stolen session alone must not be able to make one.
        var (user, refusal) = await guard.AuthorizeAsync(context, request.CurrentPassword).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (specification.Scopes.HasFlag(ApiScopes.StatusRead) && !await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "Only an administrator may create a monitoring token.");
        }

        return await CreatedAsync(context, store, user.Id, specification, options.Value).ConfigureAwait(false);
    }

    private static async Task<IResult> RevokeAsync(Guid id, HttpContext context, UserManager<TidholdUser> users, ApiTokenStore store)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        return await store.RevokeAsync(userId, id, context.RequestAborted).ConfigureAwait(false) ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    /// <summary>Stores the token and answers with it in clear, or refuses it when the account already holds the most it may.</summary>
    public static async Task<IResult> CreatedAsync(HttpContext context, ApiTokenStore store, Guid userId, ApiTokenSpecification specification, ApiTokenOptions limits)
    {
        if (await store.CreateAsync(userId, specification, context.RequestAborted).ConfigureAwait(false) is not { } created)
        {
            return TypedResults.Problem(
                $"An account holds at most {limits.MaximumPerAccount} API tokens. Revoke one first.",
                statusCode: StatusCodes.Status409Conflict,
                title: "Too many API tokens.");
        }

        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created($"{Path}/{created.Id}", created);
    }
}
