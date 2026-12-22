using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Operations;

/// <summary>
/// Posts alerts as JSON to an address the administrator chose, such as a Home Assistant webhook. A receiver that does not
/// answer, or answers 408, 429 or 5xx, is tried again up to <see cref="WebhookOptions.Attempts"/> times.
/// </summary>
internal sealed class WebhookChannel(IHttpClientFactory clients, IOptions<WebhookOptions> options, TimeProvider clock) : INotificationChannel
{
    /// <summary>Name of the HTTP client, so that tests and operators can replace its handler.</summary>
    public const string HttpClientName = "webhook";

    /// <summary>Header that carries the HMAC-SHA256 of the body when a signing secret is set.</summary>
    public const string SignatureHeader = "X-Tidhold-Signature";

    public string Name => "webhook";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.Url);

    public async Task SendAsync(Alert alert, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var address = new Uri(settings.Url);

        // Serialized once: the signature covers these exact bytes, and every attempt sends them unchanged.
        var body = JsonSerializer.SerializeToUtf8Bytes(Payload(alert, settings), JsonSerializerOptions.Web);
        var signature = string.IsNullOrEmpty(settings.SigningSecret) ? null : Sign(body, settings.SigningSecret);
        var client = clients.CreateClient(HttpClientName);
        var attempt = 0;
        while (true)
        {
            attempt++;
            cancellationToken.ThrowIfCancellationRequested();
            var failure = await AttemptAsync(client, address, body, signature, settings.AttemptTimeout, cancellationToken).ConfigureAwait(false);
            if (failure is null)
            {
                return;
            }

            if (!failure.Retryable || attempt >= settings.Attempts)
            {
                // The host only: a webhook address often carries its secret in the path or the query.
                throw new NotificationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The webhook at {address.Host} {failure.Reason} (attempt {attempt} of {settings.Attempts})."));
            }

            await Task.Delay(settings.RetryDelay, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The signature header value: <c>sha256=</c> then the lowercase hex HMAC-SHA256 of the body.</summary>
    internal static string Sign(byte[] body, string secret) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));

    private WebhookPayload Payload(Alert alert, WebhookOptions settings)
    {
        var colon = alert.Key.IndexOf(':', StringComparison.Ordinal);
        return new WebhookPayload(
            colon < 0 ? alert.Key : alert.Key[..colon],
            alert.Key,
            AlertSeverityNames.NameOf(alert.Severity),
            alert.Title,
            alert.Message,
            clock.GetUtcNow().UtcDateTime,
            string.IsNullOrWhiteSpace(settings.ServerName) ? Environment.MachineName : settings.ServerName);
    }

    private async Task<AttemptFailure?> AttemptAsync(HttpClient client, Uri address, byte[] body, string? signature, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var expiry = new CancellationTokenSource(timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, expiry.Token);
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        if (signature is not null)
        {
            request.Headers.Add(SignatureHeader, signature);
        }

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? null
                : new AttemptFailure(string.Create(CultureInfo.InvariantCulture, $"answered {(int)response.StatusCode} {response.ReasonPhrase}"), IsWorthRetrying(response.StatusCode));
        }
        catch (HttpRequestException exception)
        {
            // The kind of error only: the exception text may quote the address.
            return new AttemptFailure($"cannot be reached ({exception.HttpRequestError})", Retryable: true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Only the attempt time limit ended it. A cancellation by the caller goes up unchanged.
            return new AttemptFailure(string.Create(CultureInfo.InvariantCulture, $"gave no answer within {timeout}"), Retryable: true);
        }
    }

    private static bool IsWorthRetrying(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500;

    /// <summary>Why one attempt failed, and whether another one may succeed.</summary>
    private sealed record AttemptFailure(string Reason, bool Retryable);

    /// <summary>Body of the POST, serialized in camelCase.</summary>
    private sealed record WebhookPayload(string Kind, string Key, string Severity, string Title, string Message, DateTime Time, string Server);
}
