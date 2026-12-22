using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Emergency;

/// <summary>The lockdown as administrators see it, and lifting it (ADR 0040). Only tidholdctl starts it.</summary>
internal static class LockdownEndpoints
{
    public static RouteGroupBuilder MapLockdownEndpoints(this RouteGroupBuilder administration)
    {
        var lockdown = administration.MapGroup("/lockdown");
        lockdown.MapGet(string.Empty, async (HttpContext context, LockdownState state) => TypedResults.Ok(await state.ReadAsync(context.RequestAborted).ConfigureAwait(false)));
        lockdown.MapDelete(string.Empty, LiftAsync);
        return administration;
    }

    // Sensitive, as a sensitive setting is (ADR 0037): a stolen session alone must not end a lockdown started against it.
    private static async Task<IResult> LiftAsync(HttpContext context, LockdownState state, SensitiveChangeCheck sensitive, UserManager<TidholdUser> users)
    {
        if (sensitive.Refusal(context) is { } refusal)
        {
            return refusal;
        }

        var author = new LockdownAuthor(
            context.User.Identity?.Name ?? string.Empty,
            Guid.TryParse(users.GetUserId(context.User), out var actorId) ? actorId : null,
            context.Connection.RemoteIpAddress,
            context.Request.Path.Value ?? "/");
        await state.LiftAsync(author, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
