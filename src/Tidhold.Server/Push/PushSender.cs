using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Push;

/// <summary>What became of one notification for one device.</summary>
internal enum PushOutcome
{
    Delivered,

    /// <summary>The push service no longer knows the device (404 or 410): the subscription is deleted.</summary>
    Gone,

    /// <summary>The push service refused the notification. A device refused again and again is forgotten.</summary>
    Failed,

    /// <summary>The push service cannot answer now: no network, no answer in time, too busy. It says nothing of the device.</summary>
    Unreachable,
}

/// <summary>Posts one encrypted notification to one device's push service, signed with the server's key (RFC 8030, 8291, 8292).</summary>
internal sealed partial class PushSender(IHttpClientFactory clients, IOptions<PushOptions> options, TimeProvider clock, ILogger<PushSender> logger)
{
    /// <summary>Name of the HTTP client, so that tests and operators can replace its handler.</summary>
    public const string HttpClientName = "web-push";

    // A Topic is at most 32 characters of the base64url alphabet (RFC 8030): 24 bytes of a hash of the tag.
    private const int TopicBytes = 24;

    public async Task<PushOutcome> SendAsync(PushSubscription subscription, PushSubscriptionKeys keys, byte[] payload, ECDsa serverKey, string tag, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var endpoint = new Uri(subscription.Endpoint);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new ByteArrayContent(PushPayloadEncryptor.Encrypt(payload, keys)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("TTL", ((long)settings.TimeToLive.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation("Urgency", "normal");
        request.Headers.TryAddWithoutValidation("Topic", Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(tag)).AsSpan(0, TopicBytes)));
        request.Headers.TryAddWithoutValidation("Authorization", VapidSigner.Authorization(serverKey, endpoint, settings.Subject, clock.GetUtcNow() + settings.SignatureLifetime));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(settings.SendTimeout);
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return PushOutcome.Delivered;
            }

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return PushOutcome.Gone;
            }

            LogRefused(endpoint.Host, (int)response.StatusCode);
            return response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError ? PushOutcome.Unreachable : PushOutcome.Failed;
        }
        catch (HttpRequestException exception)
        {
            LogUnreachable(exception, endpoint.Host);
            return PushOutcome.Unreachable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the send time limit ran out, not the server's shutdown: the next notice tries again.
            LogTimedOut(endpoint.Host, settings.SendTimeout);
            return PushOutcome.Unreachable;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service {Host} refused a notification with {Status}.")]
    private partial void LogRefused(string host, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service {Host} cannot be reached. Check that the server may reach the Internet (docs/operations/notifications.md).")]
    private partial void LogUnreachable(Exception exception, string host);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service {Host} did not answer within {Timeout}.")]
    private partial void LogTimedOut(string host, TimeSpan timeout);
}
