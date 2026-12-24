using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Push;

/// <summary>
/// Notifications waiting for <see cref="PushWorker"/>. The request that caused one only adds it here and goes on, so a slow
/// push service never holds up a message, a share or an upload (ADR 0055).
/// </summary>
internal sealed partial class PushQueue(IOptions<PushOptions> options, ILogger<PushQueue> logger)
{
    private readonly Channel<PushNotice> _notices = Channel.CreateBounded<PushNotice>(new BoundedChannelOptions(options.Value.QueueSize)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleWriter = false,
    });

    /// <summary>Whether the server is set up to send any notification.</summary>
    public bool IsAvailable => !string.IsNullOrWhiteSpace(options.Value.Subject);

    public ChannelReader<PushNotice> Reader => _notices.Reader;

    public void Enqueue(PushNotice notice)
    {
        if (!IsAvailable)
        {
            return;
        }

        if (!_notices.Writer.TryWrite(notice))
        {
            LogQueueFull(notice.UserId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Web Push queue is full. A notification for account {UserId} was dropped.")]
    private partial void LogQueueFull(Guid userId);
}
