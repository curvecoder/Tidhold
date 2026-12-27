namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>Decides which answers of the server are findings.</summary>
internal static class DavOutcomeClassifier
{
    /// <summary>Classifies the answer to one request.</summary>
    /// <returns>The kind of finding, or null when the answer is one the server may give.</returns>
    public static DavFindingKind? Classify(DavRequest request, DavOutcome outcome, int smallestBodyLimitBytes)
    {
        if (outcome.LeakedCanary)
        {
            return DavFindingKind.ExternalEntity;
        }

        if (outcome.TimedOut)
        {
            return DavFindingKind.Hang;
        }

        if (outcome.ConnectionLost)
        {
            // A request refused before its body is read (a 413 above the limit, a 400 for a null character in the path, a
            // path that leaves the route of the larger limit) is answered and the connection closed while the client is
            // still sending a body too large for the socket buffers. The client sees a reset: the expected answer, not a
            // hang. Below the smallest limit of any route, the whole body is sent before the answer comes, except with a null
            // character: the address is refused before anything else is looked at.
            var refusedUnread = request.ExceedsLimit
                || request.Body.Length > smallestBodyLimitBytes
                || (request.Body.Length > 0 && request.Path.Contains("%00", StringComparison.Ordinal));
            return refusedUnread ? null : DavFindingKind.Hang;
        }

        return outcome.Status switch
        {
            null or < 500 => null,
            500 => DavFindingKind.ServerError,
            _ when IsDeliberate(request.Method, outcome) => null,
            _ => DavFindingKind.UnexpectedServerStatus,
        };
    }

    // The 5xx answers the handlers give on purpose (see src/Tidhold.Server/Dav and Calendars): 502 to a COPY or MOVE whose
    // destination is another WebDAV place of the server (RFC 4918 9.8.5), 507 when the storage quota, the disk or a
    // collection is full, 503 to a LOCK past the account's lock limit, and 503 with Retry-After when every password hash
    // computation is taken.
    private static bool IsDeliberate(string method, DavOutcome outcome) => outcome.Status switch
    {
        502 => method is "COPY" or "MOVE",
        507 => true,
        503 => outcome.RetryAfter || string.Equals(method, "LOCK", StringComparison.Ordinal),
        _ => false,
    };
}
