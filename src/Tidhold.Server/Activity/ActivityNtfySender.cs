using System.Text;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Activity;

/// <summary>
/// Posts digests to <c>{NtfyServer}/{topic}</c>. The server is the administrator's setting and the topic is only letters,
/// digits, '-' and '_', so a user cannot make the server send a request anywhere else.
/// </summary>
internal sealed class ActivityNtfySender(IHttpClientFactory clients, IOptions<ActivityOptions> options) : IDigestChannel
{
    /// <summary>Name of the HTTP client, apart from the administrator's alerts, so that tests and operators can replace its handler.</summary>
    public const string HttpClientName = "activity-ntfy";

    public string Name => "ntfy";

    public bool IsAvailable => !string.IsNullOrWhiteSpace(options.Value.NtfyServer);

    public string? AddressOf(TidholdUser user) => user.NtfyTopic;

    public async Task SendAsync(string address, ActivityDigest digest, CancellationToken cancellationToken)
    {
        // Checked again here: the database is the only thing between the topic the user gave and the address built from it.
        var topic = NtfyTopic.Parse(address) ?? throw new NotificationException("The ntfy topic of this account is not a valid topic name.");
        var target = new UriBuilder(options.Value.NtfyServer);
        target.Path = string.Join('/', target.Path.TrimEnd('/'), topic.Value);
        using var request = new HttpRequestMessage(HttpMethod.Post, target.Uri)
        {
            Content = new StringContent(digest.Body, Encoding.UTF8, "text/plain"),
        };
        request.Headers.TryAddWithoutValidation("Title", NtfyChannel.HeaderText(digest.Title));
        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new NotificationException($"ntfy answered {(int)response.StatusCode} {response.ReasonPhrase}.");
            }
        }
        catch (HttpRequestException exception)
        {
            throw new NotificationException($"ntfy cannot be reached: {exception.Message}", exception);
        }
    }
}
