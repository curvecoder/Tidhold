using System.Text.Json;

namespace Tidhold.Sync.Remote;

/// <summary>Gives a request up when nothing moves for some time, however long it takes in all.</summary>
internal sealed class IdleLimit : IDisposable
{
    private readonly TimeSpan _limit;
    private readonly CancellationToken _stop;
    private readonly CancellationTokenSource _source;

    public IdleLimit(TimeSpan limit, CancellationToken stop)
    {
        _limit = limit;
        _stop = stop;
        _source = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Reset();
    }

    /// <summary>Starts the time again. Call it for each piece that moved.</summary>
    public void Reset() => _source.CancelAfter(_limit);

    /// <summary>Runs one step of a request. A failure of the network ends the round, not only this entry.</summary>
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> step)
    {
        try
        {
            return await step(_source.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!_stop.IsCancellationRequested)
        {
            throw new ServerUnavailableException(ServerProblem.Unreachable, "The server does not answer.", retryAfter: null, exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or HttpIOException)
        {
            throw new ServerUnavailableException(ServerProblem.Unreachable, exception.Message, retryAfter: null, exception);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // The sign-in page of a public network, the error page of a proxy, or a Tidhold too old: nothing in it can be trusted.
            throw new ServerUnavailableException(ServerProblem.NotSupported, "The answer does not come from a Tidhold server that can synchronise.", retryAfter: null, exception);
        }
    }

    public void Dispose() => _source.Dispose();
}

/// <summary>Reads a file for a request, up to a length, and tells its limit that it moves. The file is not closed with it.</summary>
internal sealed class WatchedStream(Stream source, IdleLimit limit, ITransferMeter meter, long? length = null) : Stream
{
    private long _left = length ?? long.MaxValue;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await source.ReadAsync(buffer[..(int)Math.Min(buffer.Length, _left)], cancellationToken).ConfigureAwait(false);
        _left -= read;
        limit.Reset();
        meter.Add(read);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = source.Read(buffer, offset, (int)Math.Min(count, _left));
        _left -= read;
        limit.Reset();
        meter.Add(read);
        return read;
    }

    public override void Flush()
    {
        // Nothing is written through this stream.
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
