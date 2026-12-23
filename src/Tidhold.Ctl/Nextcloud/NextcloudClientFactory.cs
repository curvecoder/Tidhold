using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Nextcloud;

/// <summary>Makes the clients that talk to a Nextcloud, over one connection pool.</summary>
internal sealed class NextcloudClientFactory(IOptions<MigrationOptions> options, HttpMessageHandler handler) : IDisposable
{
    private readonly Lazy<HttpClient> http = new(() => new HttpClient(handler, disposeHandler: false) { Timeout = options.Value.RequestTimeout });

    public NextcloudClient Create(NextcloudServer server) => new(http.Value, server, options.Value.MaximumListingBytes);

    public void Dispose()
    {
        if (http.IsValueCreated)
        {
            http.Value.Dispose();
        }
    }
}
