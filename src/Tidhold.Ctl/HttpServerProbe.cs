using System.Net;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>
/// Checks the server through HTTP on this machine: /health/ready, then three smoke checks that need no account. The
/// unknown public link is logged by the server but never counted against the address (ADR 0010).
/// </summary>
internal sealed class HttpServerProbe(HttpClient client, IOptions<ReleasesOptions> options, TimeProvider timeProvider) : IServerProbe
{
    private const string ReadyPath = "/health/ready";

    private static readonly (string Path, HttpStatusCode Expected, string Meaning)[] SmokeChecks =
    [
        ("/", HttpStatusCode.OK, "the interface"),
        ("/api/account/security", HttpStatusCode.Unauthorized, "the API refusing a call without sign-in"),
        ($"/s/tidholdctl-{Guid.NewGuid():N}", HttpStatusCode.NotFound, "the public link pages"),
    ];

    public async Task<IReadOnlyList<string>> CheckAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var deadline = timeProvider.GetUtcNow() + settings.ReadyTimeout;
        while (!await IsReadyAsync(cancellationToken).ConfigureAwait(false))
        {
            if (timeProvider.GetUtcNow() >= deadline)
            {
                return [$"{new Uri(client.BaseAddress ?? new Uri(settings.ServerAddress), ReadyPath)} did not answer 200 within {settings.ReadyTimeout}."];
            }

            await Task.Delay(settings.ReadyPollInterval, timeProvider, cancellationToken).ConfigureAwait(false);
        }

        var problems = new List<string>();
        foreach (var (path, expected, meaning) in SmokeChecks)
        {
            var status = await StatusOfAsync(path, cancellationToken).ConfigureAwait(false);
            if (status != expected)
            {
                problems.Add($"{path} ({meaning}) answered {Describe(status)} instead of {(int)expected}.");
            }
        }

        return problems;
    }

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken) =>
        await StatusOfAsync(ReadyPath, cancellationToken).ConfigureAwait(false) == HttpStatusCode.OK;

    private static string Describe(HttpStatusCode? status) => status is { } code ? ((int)code).ToString(System.Globalization.CultureInfo.InvariantCulture) : "nothing";

    private async Task<HttpStatusCode?> StatusOfAsync(string path, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Value.RequestTimeout);
        try
        {
            using var response = await client.GetAsync(new Uri(path, UriKind.Relative), timeout.Token).ConfigureAwait(false);
            return response.StatusCode;
        }
        catch (HttpRequestException)
        {
            // The server is not listening yet, or no longer: the caller waits or reports it.
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The request took longer than RequestTimeout: counted as no answer.
            return null;
        }
    }
}
