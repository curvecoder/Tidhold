using Microsoft.Extensions.Options;

namespace Tidhold.Server.Previews;

/// <summary>Sets libvips up once, before any thumbnail is made (ADR 0011).</summary>
internal sealed class LibvipsStartup(IOptions<ThumbnailsOptions> options) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Untrusted loaders (ImageMagick, PDF, SVG and others marked unsafe by libvips) are refused whatever the allow-list
        // says; the operation cache would keep decoded images in memory for nothing, since each thumbnail is made once.
        NetVips.NetVips.BlockUntrusted = true;
        NetVips.Cache.Max = 0;
        NetVips.NetVips.Concurrency = options.Value.LibvipsThreads;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
