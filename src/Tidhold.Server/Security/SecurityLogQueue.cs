using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Security;

/// <summary>Bounded queue between requests and the single writer of the security log.</summary>
internal sealed class SecurityLogQueue(IOptions<SecurityLogOptions> options)
{
    private readonly Channel<string> _lines = Channel.CreateBounded<string>(new BoundedChannelOptions(options.Value.QueueCapacity)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    private long _dropped;

    public ChannelReader<string> Reader => _lines.Reader;

    public void Enqueue(string line)
    {
        if (!_lines.Writer.TryWrite(line))
        {
            Interlocked.Increment(ref _dropped);
        }
    }

    public long TakeDroppedCount() => Interlocked.Exchange(ref _dropped, 0);
}
