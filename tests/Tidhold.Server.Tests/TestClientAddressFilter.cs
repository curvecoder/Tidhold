using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Tidhold.Server.Tests;

/// <summary>
/// The in-memory test server gives requests no client address. This filter, first in the pipeline, takes it from a test
/// header, as Kestrel would from the connection.
/// </summary>
internal sealed class TestClientAddressFilter : IStartupFilter
{
    public const string Header = "X-Test-Client-Address";

    /// <summary>The address the server listens on in these tests, on its local network.</summary>
    public static readonly IPAddress ServerAddress = IPAddress.Parse("192.0.2.10");

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            if (context.Request.Headers.TryGetValue(Header, out var value) && IPAddress.TryParse(value.ToString(), out var address))
            {
                context.Connection.RemoteIpAddress = address;
                context.Connection.LocalIpAddress = ServerAddress;
            }

            return nextMiddleware(context);
        });
        next(app);
    };
}
