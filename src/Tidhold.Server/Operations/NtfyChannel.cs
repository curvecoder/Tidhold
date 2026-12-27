using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Operations;

/// <summary>Publishes alerts to an ntfy topic, which pushes them to the administrator's phone (ADR 0023).</summary>
internal sealed class NtfyChannel(IHttpClientFactory clients, IOptions<NtfyOptions> options) : INotificationChannel
{
    /// <summary>Name of the HTTP client, so that tests and operators can replace its handler.</summary>
    public const string HttpClientName = "ntfy";

    public string Name => "ntfy";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.Url);

    public async Task SendAsync(Alert alert, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.Url))
        {
            Content = new StringContent(alert.Message, Encoding.UTF8, "text/plain"),
        };

        // ntfy reads the title from a header, which carries one line of ASCII: anything else would make the send throw.
        request.Headers.TryAddWithoutValidation("Title", HeaderText(alert.Title));
        request.Headers.Add("Tags", "warning");
        if (!string.IsNullOrEmpty(settings.AccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.AccessToken);
        }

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

    /// <summary>The title as one line of printable ASCII, the only text an HTTP header carries safely.</summary>
    internal static string HeaderText(string title)
    {
        var text = new string([.. title.Normalize(System.Text.NormalizationForm.FormD)
            .Where(character => character is >= ' ' and <= '~' || character is '\r' or '\n')
            .Select(character => character is '\r' or '\n' ? ' ' : character)]);
        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
