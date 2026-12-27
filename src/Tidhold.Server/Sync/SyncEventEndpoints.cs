using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using Tidhold.Server.Dav;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>The stream that wakes a synchronisation client when its files change.</summary>
internal static class SyncEventEndpoints
{
    /// <summary>Event sent when something changed. The client then reads the journal.</summary>
    public const string ChangedEvent = "changed";

    /// <summary>Empty event that keeps an idle stream open through the proxies.</summary>
    public const string KeepAliveEvent = "ping";

    public static async Task<IResult> StreamAsync(
        HttpContext context, FileRequestResolver resolver, SyncSignals signals, IServiceScopeFactory scopes, IOptions<SyncOptions> options, TimeProvider time)
    {
        var (root, _, failure) = await resolver.ResolveListedAsync(context, string.Empty).ConfigureAwait(false);
        if (root is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (signals.Subscribe(root) is not { } subscription)
        {
            return TypedResults.Problem("Too many devices of this account wait for changes.", statusCode: StatusCodes.Status429TooManyRequests, title: "Too many open streams.");
        }

        // Removed with the response even if the stream is never read, so that it cannot hold one of the account's places.
        context.Response.RegisterForDispose(subscription);

        // nginx, and Nginx Proxy Manager with it, holds a response until its buffer fills unless told not to.
        context.Response.Headers["X-Accel-Buffering"] = "no";
        var share = FileRequestResolver.ShareIdOf(context);

        // The request was signed in with this header, so it has the form the handler reads.
        var authorization = context.Request.Headers.Authorization.ToString();
        return TypedResults.ServerSentEvents(EventsAsync(subscription, () => IsStillValidAsync(scopes, authorization, root, share), options.Value, time, context.RequestAborted));
    }

    private static async IAsyncEnumerable<SseItem<string>> EventsAsync(
        SyncSignals.Subscription subscription, Func<Task<bool>> isStillValid, SyncOptions limits, TimeProvider time, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var closesAt = time.GetUtcNow() + limits.StreamLifetime;
        yield return new SseItem<string>(string.Empty, KeepAliveEvent);
        while (time.GetUtcNow() < closesAt)
        {
            var changed = await WaitAsync(subscription, limits.KeepAliveInterval, time, cancellationToken).ConfigureAwait(false);

            // The sign-in of a long response is checked once by the server. A revoked password or a disabled account stops here.
            if (!await isStillValid().ConfigureAwait(false))
            {
                yield break;
            }

            yield return new SseItem<string>(string.Empty, changed ? ChangedEvent : KeepAliveEvent);
        }
    }

    // True when something changed, false when the keep-alive interval passed first. A client that leaves ends the stream.
    private static async Task<bool> WaitAsync(SyncSignals.Subscription subscription, TimeSpan interval, TimeProvider time, CancellationToken cancellationToken)
    {
        using var tick = new CancellationTokenSource(interval, time);
        using var both = CancellationTokenSource.CreateLinkedTokenSource(tick.Token, cancellationToken);
        try
        {
            return await subscription.Reader.ReadAsync(both.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (tick.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // Only the keep-alive interval ran out: the caller sends an empty event and waits again.
            return false;
        }
    }

    private static async Task<bool> IsStillValidAsync(IServiceScopeFactory scopes, string authorization, FileAccessGrant root, Guid? share)
    {
        if (AppPasswordAuthenticationHandler.ReadCredentials(authorization[AppPasswordAuthenticationHandler.BasicPrefix.Length..]) is not var (userName, password))
        {
            return false;
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var verified = await scope.ServiceProvider.GetRequiredService<AppPasswordStore>().VerifyAsync(userName, password, CancellationToken.None).ConfigureAwait(false);

            if (verified is null or { FolderDetached: true })
            {
                return false;
            }

            if (share is { } shareId)
            {
                // Taken back, moved or given with another right: the client opens another stream, and learns it.
                var decision = await scope.ServiceProvider.GetRequiredService<FileAccessPolicy>()
                    .AuthorizeAsync(verified.User.Id, FileSpace.Share(shareId), RelativePath.Root, SpaceAccess.Read, SpaceRoot.SingleEntry, CancellationToken.None).ConfigureAwait(false);
                return verified.Folder is null && decision.Grant == root;
            }

            // A folder renamed since then is followed by its password, but not by this stream: the client opens another one.
            return string.Equals(verified.Folder ?? string.Empty, root.SpaceFolder, StringComparison.Ordinal);
        }
    }
}
