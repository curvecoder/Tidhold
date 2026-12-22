using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Api;
using Tidhold.Server.Data;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Activity;

/// <summary>The caller's own activity feed and the channels their digests go to (ADR 0034).</summary>
internal static class ActivityEndpoints
{
    public static IEndpointRouteBuilder MapActivityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var activity = endpoints.MapGroup("/api/activity").RequireAuthorization().WithMetadata(new Accounts.RequestBodyLimit(endpoints.ServiceProvider)).CookieOnly();
        activity.MapGet(string.Empty, ListAsync);
        activity.MapPost("/read", MarkReadAsync);
        activity.MapGet("/delivery", GetDeliveryAsync);
        activity.MapPut("/delivery", SetDeliveryAsync);
        activity.MapPost("/delivery/confirm", ConfirmEmailAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database, IOptions<ActivityOptions> options)
    {
        if (CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var mine = database.ActivityEntries.AsNoTracking().Where(entry => entry.RecipientId == userId);
        var entries = await mine.OrderByDescending(entry => entry.Id).Take(options.Value.MaximumListed).ToListAsync(context.RequestAborted).ConfigureAwait(false);
        var unread = await mine.CountAsync(entry => entry.ReadAt == null, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.Ok(new ActivityFeed([.. entries.Select(ActivityItem.Of)], unread));
    }

    private static async Task<IResult> MarkReadAsync(HttpContext context, UserManager<TidholdUser> users, TidholdDbContext database, TimeProvider clock)
    {
        if (CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var now = clock.GetUtcNow();
        await database.ActivityEntries
            .Where(entry => entry.RecipientId == userId && entry.ReadAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.ReadAt, now), context.RequestAborted)
            .ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetDeliveryAsync(
        HttpContext context, UserManager<TidholdUser> users, EmailConfirmationService confirmations, IOptions<ActivityOptions> activity, IMailSubmitter mail)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(new ActivityDelivery(
            user.NotificationEmail,
            await confirmations.PendingAddressAsync(user.Id, context.RequestAborted).ConfigureAwait(false),
            user.NtfyTopic,
            EmailAvailable: mail.IsConfigured,
            NtfyAvailable: !string.IsNullOrWhiteSpace(activity.Value.NtfyServer),
            activity.Value.NtfyTopicMinimumLength));
    }

    private static async Task<IResult> SetDeliveryAsync(
        HttpContext context, DeliveryRequest request, UserManager<TidholdUser> users, EmailConfirmationService confirmations, IOptions<ActivityOptions> activity, IMailSubmitter mail)
    {
        var email = EmailAddress.Parse(request.Email);
        var topic = NtfyTopic.Parse(request.NtfyTopic, activity.Value.NtfyTopicMinimumLength);
        if (ValidationErrors(request, email, topic, activity.Value.NtfyTopicMinimumLength, mail) is { } errors)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        if (await ChangeEmailAsync(user, email, confirmations, context.RequestAborted).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        user.NtfyTopic = topic?.Value;
        var updated = await users.UpdateAsync(user).ConfigureAwait(false);
        return updated.Succeeded ? TypedResults.NoContent() : TypedResults.ValidationProblem(Accounts.IdentityErrors.ToDictionary(updated));
    }

    private static Dictionary<string, string[]>? ValidationErrors(DeliveryRequest request, EmailAddress? email, NtfyTopic? topic, int minimumLength, IMailSubmitter mail)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (email is null && !string.IsNullOrEmpty(request.Email))
        {
            errors["email"] = [$"Enter one e-mail address of at most {EmailAddress.MaximumLength} characters, such as name@example.org."];
        }
        else if (email is not null && !mail.IsConfigured)
        {
            errors["email"] = ["This server cannot send e-mail."];
        }

        if (topic is null && !string.IsNullOrEmpty(request.NtfyTopic))
        {
            errors["ntfyTopic"] = [$"A topic has {minimumLength} to {NtfyTopic.MaximumLength} letters, digits, '-' or '_'."];
        }

        return errors.Count > 0 ? errors : null;
    }

    /// <summary>
    /// Stops the e-mails, keeps the confirmed address, or mails a code to a new one. The confirmed address keeps receiving the
    /// digests until the new one is confirmed, so a mistyped address loses nothing.
    /// </summary>
    private static async Task<IResult?> ChangeEmailAsync(TidholdUser user, EmailAddress? email, EmailConfirmationService confirmations, CancellationToken cancellationToken)
    {
        if (email is null || string.Equals(email.Value, user.NotificationEmail, StringComparison.Ordinal))
        {
            user.NotificationEmail = email?.Value;
            await confirmations.CancelAsync(user.Id, cancellationToken).ConfigureAwait(false);
            return null;
        }

        return await confirmations.RequestAsync(user, email, cancellationToken).ConfigureAwait(false) switch
        {
            ConfirmationMailOutcome.LimitReached => TypedResults.Problem(
                statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many confirmation e-mails were sent today. Try again tomorrow."),
            ConfirmationMailOutcome.NotSent => TypedResults.Problem(
                statusCode: StatusCodes.Status502BadGateway, detail: "The confirmation e-mail could not be sent. Try again later."),
            _ => null,
        };
    }

    private static async Task<IResult> ConfirmEmailAsync(HttpContext context, ConfirmationRequest request, UserManager<TidholdUser> users, EmailConfirmationService confirmations)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var error = await confirmations.ConfirmAsync(user, request.Code, context.RequestAborted).ConfigureAwait(false) switch
        {
            ConfirmationOutcome.Confirmed => null,
            ConfirmationOutcome.NothingPending => "No e-mail address is waiting for confirmation.",
            ConfirmationOutcome.Unusable => "This code can no longer be used. Save the address again to receive a new one.",
            _ => "This is not the code that was sent. Check the last e-mail from Tidhold.",
        };
        return error is null ? TypedResults.NoContent() : TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["code"] = [error] });
    }

    private static Guid? CallerOf(HttpContext context, UserManager<TidholdUser> users) =>
        Guid.TryParse(users.GetUserId(context.User), out var userId) ? userId : null;
}
