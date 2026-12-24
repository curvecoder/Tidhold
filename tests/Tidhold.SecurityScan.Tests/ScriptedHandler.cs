using System.Net;

namespace Tidhold.SecurityScan.Tests;

/// <summary>An HTTP handler that answers as the test says, and keeps the requests it saw with their Authorization header.</summary>
internal sealed class ScriptedHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    public List<(string Method, string Path, string Authorization)> Seen { get; } = [];

    public static ScriptedHandler Always(HttpStatusCode status, string body = "") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Seen)
        {
            Seen.Add((request.Method.Method, request.RequestUri?.AbsolutePath ?? string.Empty, request.Headers.Authorization?.ToString() ?? string.Empty));
        }

        return answer(request, cancellationToken);
    }
}
