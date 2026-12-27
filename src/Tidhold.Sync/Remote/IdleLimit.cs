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

    /// <summary>Stops the time during a wait the server asked for, which is no silence of the server.</summary>
    public async Task PauseAsync(Func<CancellationToken, Task> wait)
    {
        _source.CancelAfter(Timeout.InfiniteTimeSpan);
        await wait(_stop).ConfigureAwait(false);
        Reset();
    }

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

/// <summary>
/// Reads a piece of a file for a request, and tells its limit that it moves. The file is closed with it. What goes wrong with
/// the file concerns this file only: left as it is, the client of .NET would take it for an error of the network.
/// </summary>
internal sealed class WatchedStream(Stream source, IdleLimit limit, ITransferMeter meter, long length) : Stream
{
    private long _left = length;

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
        var piece = buffer[..(int)Math.Min(buffer.Length, _left)];
        try
        {
            return Count(await source.ReadAsync(piece, cancellationToken).ConfigureAwait(false), piece.Length);
        }
        catch (IOException exception)
        {
            throw new SyncException(exception.Message, exception);
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count)
    {
        var wanted = (int)Math.Min(count, _left);
        try
        {
            return Count(source.Read(buffer, offset, wanted), wanted);
        }
        catch (IOException exception)
        {
            throw new SyncException(exception.Message, exception);
        }
    }

    public override void Flush()
    {
        // Nothing is written through this stream.
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            source.Dispose();
        }

        base.Dispose(disposing);
    }

    private int Count(int read, int wanted)
    {
        if (read == 0 && wanted > 0)
        {
            throw new SyncException("The file became shorter while it was sent.");
        }

        _left -= read;
        limit.Reset();
        meter.Add(read);
        return read;
    }
}
