using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Chat;

/// <summary>Routes of the chat module, mapped only when it is switched on (ADR 0026).</summary>
internal static class ChatEndpoints
{
    /// <summary>Event that carries a new message on the stream.</summary>
    public const string MessageEvent = "message";

    /// <summary>Empty event that keeps an idle stream open through the proxies.</summary>
    public const string KeepAliveEvent = "ping";

    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var chat = endpoints.MapGroup("/api/chat").RequireAuthorization();
        var bodyLimit = new ChatBodyLimit(endpoints.ServiceProvider);
        chat.MapGet("/conversations", ListAsync);
        chat.MapPost("/conversations", CreateAsync).WithMetadata(bodyLimit);
        chat.MapGet("/conversations/{id:guid}/messages", MessagesAsync);
        chat.MapPost("/conversations/{id:guid}/messages", SendAsync).WithMetadata(bodyLimit);
        chat.MapPost("/conversations/{id:guid}/read", MarkReadAsync);
        chat.MapDelete("/conversations/{id:guid}/membership", LeaveAsync);
        chat.MapGet("/events", Events);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(HttpContext context, UserManager<TidholdUser> users, ChatService chat) =>
        ShareEndpoints.CallerOf(context, users) is { } caller
            ? TypedResults.Ok(await chat.ListAsync(caller, context.RequestAborted).ConfigureAwait(false))
            : TypedResults.Unauthorized();

    private static async Task<IResult> CreateAsync(HttpContext context, CreateConversationRequest request, UserManager<TidholdUser> users, ChatService chat) =>
        ShareEndpoints.CallerOf(context, users) is { } caller
            ? await chat.CreateAsync(caller, request, context.RequestAborted).ConfigureAwait(false)
            : TypedResults.Unauthorized();

    private static async Task<IResult> MessagesAsync(HttpContext context, Guid id, long? before, UserManager<TidholdUser> users, ChatService chat) =>
        ShareEndpoints.CallerOf(context, users) is { } caller
            ? await chat.MessagesAsync(caller, id, before, context.RequestAborted).ConfigureAwait(false)
            : TypedResults.Unauthorized();

    private static async Task<IResult> SendAsync(HttpContext context, Guid id, SendMessageRequest request, UserManager<TidholdUser> users, ChatService chat) =>
        ShareEndpoints.CallerOf(context, users) is { } caller
            ? await chat.SendAsync(caller, id, request, context.RequestAborted).ConfigureAwait(false)
            : TypedResults.Unauthorized();

    private static async Task<IResult> MarkReadAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, ChatService chat) =>
        ShareEndpoints.CallerOf(context, users) is { } caller
            ? await chat.MarkReadAsync(caller, id, context.RequestAborted).ConfigureAwait(false)
            : TypedResults.Unauthorized();

    private static async Task<IResult> LeaveAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, ChatService chat) =>
        ShareEndpoints.CallerOf(context, users) is { } caller
            ? await chat.LeaveAsync(caller, id, context.RequestAborted).ConfigureAwait(false)
            : TypedResults.Unauthorized();

    private static IResult Events(
        HttpContext context, UserManager<TidholdUser> users, ChatEvents events, ChatSessionCheck session, IOptions<ChatOptions> options, TimeProvider time)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } caller)
        {
            return TypedResults.Unauthorized();
        }

        var subscription = events.Subscribe(caller);
        if (subscription is null)
        {
            return TypedResults.Problem("Too many open chat windows.", statusCode: StatusCodes.Status429TooManyRequests);
        }

        // Removed with the response even if the stream is never read, so that it cannot hold one of the account's places.
        context.Response.RegisterForDispose(subscription);

        // nginx, and Nginx Proxy Manager with it, holds a response until its buffer fills unless told not to.
        context.Response.Headers["X-Accel-Buffering"] = "no";
        return TypedResults.ServerSentEvents(StreamAsync(subscription, session.For(context.User), options.Value, time, context.RequestAborted));
    }

    private static async IAsyncEnumerable<SseItem<ChatMessageView?>> StreamAsync(
        ChatEvents.Subscription subscription, ChatSessionCheck.Session session, ChatOptions limits, TimeProvider time, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var _ = subscription;
        var closesAt = time.GetUtcNow() + limits.StreamLifetime;
        yield return new SseItem<ChatMessageView?>(null, KeepAliveEvent);
        while (time.GetUtcNow() < closesAt)
        {
            var received = await WaitAsync(subscription, limits.KeepAliveInterval, time, cancellationToken).ConfigureAwait(false);

            // The session is checked again before anything is sent: a disabled account or a session ended elsewhere stops
            // receiving at once instead of at the end of the stream's lifetime.
            if (!await session.IsValidAsync(cancellationToken).ConfigureAwait(false))
            {
                yield break;
            }

            if (!received)
            {
                yield return new SseItem<ChatMessageView?>(null, KeepAliveEvent);
                continue;
            }

            while (subscription.Reader.TryRead(out var message))
            {
                yield return new SseItem<ChatMessageView?>(message, MessageEvent);
            }
        }
    }

    // True when a message is waiting, false when the keep-alive interval passed first. A client that leaves ends the stream.
    private static async Task<bool> WaitAsync(ChatEvents.Subscription subscription, TimeSpan interval, TimeProvider time, CancellationToken cancellationToken)
    {
        using var tick = new CancellationTokenSource(interval, time);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(tick.Token, cancellationToken);
        try
        {
            return await subscription.Reader.WaitToReadAsync(both.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (tick.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // Only the keep-alive interval ran out: the caller sends an empty event and waits again.
            return false;
        }
    }
}
