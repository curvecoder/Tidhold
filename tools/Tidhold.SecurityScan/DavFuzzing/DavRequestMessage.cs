namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>Turns a generated request into the message HttpClient sends, with the real credentials added at the last moment.</summary>
internal static class DavRequestMessage
{
    public static HttpRequestMessage Create(DavRequest request, Uri address, DavCredentials credentials)
    {
        var message = new HttpRequestMessage(new HttpMethod(request.Method), address);
        if (!request.Body.IsEmpty)
        {
            message.Content = new ReadOnlyMemoryContent(request.Body);
        }

        var authorization = request.Credential == DavCredential.Broken ? request.BrokenAuthorization : credentials.Header(request.Credential);
        if (authorization is not null)
        {
            message.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        foreach (var header in request.Headers.Where(header => !IsContentHeader(header.Name)))
        {
            message.Headers.TryAddWithoutValidation(header.Name, header.Value);
        }

        // Content-Type and the other content headers belong to the body. Without a body they are not sent.
        foreach (var header in request.Headers.Where(header => IsContentHeader(header.Name)))
        {
            message.Content?.Headers.TryAddWithoutValidation(header.Name, header.Value);
        }

        return message;
    }

    private static bool IsContentHeader(string name) => name.StartsWith("Content-", StringComparison.OrdinalIgnoreCase);
}
