using System.Net;

namespace Tidhold.SecurityScan.Tests;

/// <summary>
/// Lets the fuzzer's raw paths through the in-memory test server, which reads them with Uri.GetComponents and refuses a Uri
/// created without canonicalization. Kestrel reads the raw request line, so the real runs need no such step.
/// </summary>
internal sealed class CanonicalUriHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { } raw || !Uri.TryCreate(raw.OriginalString, UriKind.Absolute, out var canonical))
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        request.RequestUri = canonical;
        try
        {
            return await base.SendAsync(request, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // The test host refuses a path holding a null character before the server sees it. Kestrel answers 400.
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }
    }
}
