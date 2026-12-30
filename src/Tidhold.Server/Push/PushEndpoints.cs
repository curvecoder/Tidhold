using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Api;
using Tidhold.Server.Data;

namespace Tidhold.Server.Push;

/// <summary>The devices the caller receives notifications on, and the kinds they turned off (ADR 0055).</summary>
internal static class PushEndpoints
{
    public static IEndpointRouteBuilder MapPushEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var push = endpoints.MapGroup("/api/push").RequireAuthorization().WithMetadata(new Accounts.RequestBodyLimit(endpoints.ServiceProvider)).CookieOnly();
        push.MapGet(string.Empty, GetAsync);
        push.MapPost("/devices", AddDeviceAsync);
        push.MapDelete("/devices/{id:long}", RemoveDeviceAsync);
        push.MapPut("/kinds", SetKindsAsync);
        push.MapPost("/test", SendTestAsync);
        return endpoints;
    }

    private static async Task<IResult> GetAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database, PushQueue queue, PushServerKeys keys)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var devices = await database.PushSubscriptions.AsNoTracking()
            .Where(device => device.UserId == user.Id)
            .OrderBy(device => device.Id)
            .Select(device => new PushDeviceView(device.Id, device.DeviceName, device.CreatedAt, device.Endpoint))
            .ToListAsync(context.RequestAborted)
            .ConfigureAwait(false);
        var publicKey = queue.IsAvailable ? VapidSigner.PublicKeyOf(await keys.GetAsync(context.RequestAborted).ConfigureAwait(false)) : null;
        return TypedResults.Ok(new PushState(queue.IsAvailable, publicKey, PushKindChoice.Of(user.MutedPushKinds), devices));
    }

    private static async Task<IResult> AddDeviceAsync(
        HttpContext context, PushDeviceRequest request, UserManager<TidholdUser> users, PushDeviceRegistry registry, PushQueue queue, IOptions<PushOptions> options)
    {
        var settings = options.Value;
        if (!queue.IsAvailable)
        {
            return TypedResults.Problem("Notifications on devices are not set up on this server.", statusCode: StatusCodes.Status409Conflict);
        }

        var keys = PushSubscriptionKeys.Parse(request.PublicKey ?? string.Empty, request.Authentication ?? string.Empty);
        var endpointAccepted = new PushEndpointPolicy(settings.AllowedServiceHosts, settings.MaximumEndpointLength).Accepts(request.Endpoint ?? string.Empty);
        if (keys is null || !endpointAccepted)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [keys is null ? "keys" : "endpoint"] = [keys is null ? "The browser gave keys this server cannot use." : "This browser's push service is not one this server sends to."],
            });
        }

        if (await users.GetUserAsync(context.User).ConfigureAwait(false) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        var device = new PushDeviceRequest(request.Endpoint, request.PublicKey, request.Authentication, DeviceNameOf(request.DeviceName, settings.DeviceNameMaximumLength));
        var saved = await registry.SaveAsync(user.Id, device, context.RequestAborted).ConfigureAwait(false);
        return saved is null
            ? TypedResults.Problem("This device receives the notifications of another account.", statusCode: StatusCodes.Status409Conflict)
            : TypedResults.Ok(new PushDeviceView(saved.Id, saved.DeviceName, saved.CreatedAt, saved.Endpoint));
    }

    private static async Task<IResult> RemoveDeviceAsync(HttpContext context, long id, UserManager<TidholdUser> users, TidholdDbContext database)
    {
        var userId = Guid.TryParse(users.GetUserId(context.User), out var caller) ? caller : Guid.Empty;
        var removed = await database.PushSubscriptions.Where(device => device.Id == id && device.UserId == userId)
            .ExecuteDeleteAsync(context.RequestAborted)
            .ConfigureAwait(false);
        return removed == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    private static async Task<IResult> SetKindsAsync(HttpContext context, PushKindChoice request, UserManager<TidholdUser> users)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        user.MutedPushKinds = request.ToMuted();
        var updated = await users.UpdateAsync(user).ConfigureAwait(false);
        return updated.Succeeded ? TypedResults.NoContent() : TypedResults.ValidationProblem(Accounts.IdentityErrors.ToDictionary(updated));
    }

    private static async Task<IResult> SendTestAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database, PushQueue queue, PushTestLimiter limiter)
    {
        if (!queue.IsAvailable)
        {
            return TypedResults.Problem("Notifications on devices are not set up on this server.", statusCode: StatusCodes.Status409Conflict);
        }

        var userId = Guid.TryParse(users.GetUserId(context.User), out var caller) ? caller : Guid.Empty;
        if (!await database.PushSubscriptions.AnyAsync(device => device.UserId == userId, context.RequestAborted).ConfigureAwait(false))
        {
            return TypedResults.Problem("No device of yours receives notifications yet.", statusCode: StatusCodes.Status409Conflict);
        }

        if (!limiter.TryTake(userId))
        {
            return TypedResults.Problem("A test was sent a moment ago. Try again later.", statusCode: StatusCodes.Status429TooManyRequests);
        }

        queue.Enqueue(new PushNotice(userId, PushKinds.None, "Tidhold", "Notifications reach this device.", TranslateBody: true, "/#/account", "test"));
        return TypedResults.Accepted((string?)null);
    }

    // Only what a person reads: control characters are dropped, and an empty name says which kind of device it is not.
    private static string DeviceNameOf(string? asked, int maximumLength)
    {
        var name = new string([.. (asked ?? string.Empty).Where(character => !char.IsControl(character))]).Trim();
        if (name.Length == 0)
        {
            return "Browser";
        }

        return name.Length <= maximumLength ? name : name[..maximumLength];
    }
}

/// <summary>What the account screen shows: whether the server sends notifications, its key, the kinds and the devices.</summary>
internal sealed record PushState(bool Available, string? PublicKey, PushKindChoice Kinds, IReadOnlyList<PushDeviceView> Devices);

/// <summary>One device. <paramref name="Endpoint"/> lets the page find the device it runs on.</summary>
internal sealed record PushDeviceView(long Id, string Name, DateTimeOffset CreatedAt, string Endpoint);

/// <summary>A browser's subscription, as <c>PushSubscription.toJSON()</c> gives it, with a name for the device.</summary>
internal sealed record PushDeviceRequest(string? Endpoint, string? PublicKey, string? Authentication, string? DeviceName);

/// <summary>The kinds the account receives.</summary>
internal sealed record PushKindChoice(bool Messages, bool Shares, bool Drops)
{
    public static PushKindChoice Of(PushKinds muted) =>
        new(!muted.HasFlag(PushKinds.Messages), !muted.HasFlag(PushKinds.Shares), !muted.HasFlag(PushKinds.Drops));

    public PushKinds ToMuted() =>
        (Messages ? PushKinds.None : PushKinds.Messages) | (Shares ? PushKinds.None : PushKinds.Shares) | (Drops ? PushKinds.None : PushKinds.Drops);
}
