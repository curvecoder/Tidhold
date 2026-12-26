using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Api;
using Tidhold.Server.Calendars;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Dav;

/// <summary>The app passwords of the signed-in account, from the Account page (ADR 0027).</summary>
internal static class AppPasswordEndpoints
{
    public static IEndpointRouteBuilder MapAppPasswordEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var passwords = endpoints.MapGroup("/api/account/app-passwords")
            .RequireAuthorization()
            .CookieOnly()
            .WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider));
        passwords.MapGet(string.Empty, ListAsync);
        passwords.MapPost(string.Empty, CreateAsync);
        passwords.MapDelete("/{id:guid}", RevokeAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, AppPasswordStore store)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        var listed = await store.ListAsync(userId, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(listed.OrderByDescending(password => password.CreatedAt).ToList());
    }

    private static async Task<IResult> CreateAsync(
        HttpContext context,
        CreateAppPasswordRequest request,
        SecondFactorChangeGuard guard,
        AccountInputLimits limits,
        AppPasswordStore store,
        AppPasswordFolderResolver folders,
        EnabledModules modules,
        HomePathFollower follower,
        IOptions<DavOptions> options)
    {
        var name = request.Name.Trim();
        if (name.Length == 0 || name.Length > options.Value.NameMaximumLength)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["name"] = [$"Give a name of 1 to {options.Value.NameMaximumLength} characters."],
            });
        }

        var (scope, scopeError) = ReadScope(request, modules);
        if (scopeError is not null)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["scope"] = [scopeError] });
        }

        if (limits.Check(new CurrentPasswordRequest(request.CurrentPassword)) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        // The password is asked again, and a session opened with two factors when the account has them: an app password
        // lasts until it is revoked, so a stolen session alone must not be able to make one.
        var (user, refusal) = await guard.AuthorizeAsync(context, request.CurrentPassword).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (await store.CountAsync(user.Id, context.RequestAborted).ConfigureAwait(false) >= options.Value.MaximumAppPasswords)
        {
            return TypedResults.Problem(
                $"An account holds at most {options.Value.MaximumAppPasswords} app passwords. Revoke one first.",
                statusCode: StatusCodes.Status409Conflict,
                title: "Too many app passwords.");
        }

        using var held = await follower.HoldAsync(user.Id, context.RequestAborted).ConfigureAwait(false);
        var (folder, folderError) = await folders.ResolveAsync(user.Id, request.Folder, context.RequestAborted).ConfigureAwait(false);
        if (folderError is not null)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["folder"] = [folderError] });
        }

        var created = await store.CreateAsync(user.Id, name, folder, scope, context.RequestAborted).ConfigureAwait(false);
        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created($"/api/account/app-passwords/{created.Id}", created);
    }

    // A password for calendars opens no file, so a folder would mean nothing on it: refusing it tells the user at once.
    private static (AppPasswordScope Scope, string? Error) ReadScope(CreateAppPasswordRequest request, EnabledModules modules)
    {
        if (AppPasswordScopes.Parse(request.Scope) is not { } scope)
        {
            return (AppPasswordScope.Files, "Choose files or calendars and contacts.");
        }

        if (scope == AppPasswordScope.Calendars && !modules.List().Contains(CalendarRegistration.ModuleName, StringComparer.Ordinal))
        {
            return (scope, "Calendars and contacts are switched off on this server.");
        }

        return scope == AppPasswordScope.Calendars && !string.IsNullOrWhiteSpace(request.Folder)
            ? (scope, "A password for calendars and contacts opens no folder.")
            : (scope, null);
    }

    private static async Task<IResult> RevokeAsync(Guid id, HttpContext context, UserManager<TidholdUser> users, AppPasswordStore store)
    {
        if (!Guid.TryParse(users.GetUserId(context.User), out var userId))
        {
            return TypedResults.Unauthorized();
        }

        return await store.RevokeAsync(userId, id, context.RequestAborted).ConfigureAwait(false)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }
}
