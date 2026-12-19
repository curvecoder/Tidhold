using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace Tidhold.Server.Tests;

/// <summary>Sends a request as if it arrived on a TCP connection from a given address, which HttpClient cannot set.</summary>
internal static class RequestSender
{
    public static Task<HttpContext> SendFromAsync(
        this TestServer server,
        string remoteAddress,
        string path,
        string? forwardedFor = null,
        CancellationToken cancellationToken = default) =>
        server.SendAsync(
            context =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
                context.Request.Method = HttpMethods.Get;
                context.Request.Path = path;
                if (forwardedFor is not null)
                {
                    context.Request.Headers["X-Forwarded-For"] = forwardedFor;
                }
            },
            cancellationToken);
}
