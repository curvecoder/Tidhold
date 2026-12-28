using System.Net;

namespace Tidhold.Server.Access;

/// <summary>
/// Answers 403 to a client outside the signed-in area networks, when that list is not empty (ADR 0039). Link pages stay open
/// to everyone, since the people they are sent to have no account and may be anywhere, and so do the health probes and the
/// files those pages load.
/// The server's own host passes only for the pages tidholdctl checks after an update, and only when the request came straight
/// from it, through loopback or through the address the server listens on, which is then both ends of the connection: a proxy on the same host that is not declared makes every visitor look local, and its forwarded headers give it
/// away.
/// </summary>
internal sealed class SignedInAreaMiddleware(RequestDelegate next, AllowedNetworkLists lists)
{
    // Routes and files of the server, not choices: public and drop link pages under /s/, the probes of the service manager and
    // of tidholdctl under /health/, and the files a link page loads.
    private static readonly PathString[] OpenPrefixes = ["/s", "/health"];
    private static readonly PathString[] OpenFiles = ["/public-link.css", "/favicon.svg", "/robots.txt"];

    // The pages tidholdctl checks besides /health and /s (src/Tidhold.Ctl/HttpServerProbe.cs).
    private static readonly PathString[] ProbedPages = ["/", "/api/account/security"];

    // Headers a proxy adds, before and after the forwarded headers middleware reads them.
    private static readonly string[] ForwardingHeaders = ["X-Forwarded-For", "X-Original-For", "Forwarded", "X-Real-IP"];

    public async Task InvokeAsync(HttpContext context)
    {
        if (IsOpenToEveryone(context.Request.Path)
            || IsProbeFromTheServerHost(context)
            || (await lists.SignedInAreaAsync(context.RequestAborted).ConfigureAwait(false)).Allows(context.Connection.RemoteIpAddress))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        await TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "Tidhold is not available from this network.")
            .ExecuteAsync(context)
            .ConfigureAwait(false);
    }

    private static bool IsOpenToEveryone(PathString path) =>
        OpenPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
        || OpenFiles.Any(file => path.Equals(file, StringComparison.OrdinalIgnoreCase));

    private static bool IsProbeFromTheServerHost(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } client
        && (IPAddress.IsLoopback(client) || client.Equals(context.Connection.LocalIpAddress))
        && ProbedPages.Any(page => context.Request.Path.Equals(page, StringComparison.Ordinal))
        && !ForwardingHeaders.Any(context.Request.Headers.ContainsKey);
}
