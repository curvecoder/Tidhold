namespace Tidhold.Server.Calendars;

/// <summary>
/// A read-only stream that passes on at most <paramref name="maximumBytes"/> of another one and then ends, telling with
/// <see cref="Exceeded"/> that more followed. A body sent without a length is read this way, so that an import past its
/// limit is answered with a clear refusal rather than cut off by the server mid-way.
/// </summary>
internal sealed class LengthLimitedReadStream(Stream inner, long maximumBytes) : Stream
{
    private long _read;

    /// <summary>Whether the stream held more than the limit. Only the first byte past it was read.</summary>
    public bool Exceeded => _read > maximumBytes;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _read;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var read = inner.Read(buffer[..Allowed(buffer.Length)]);
        return Counted(read);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer[..Allowed(buffer.Length)], cancellationToken).ConfigureAwait(false);
        return Counted(read);
    }

    public override void Flush()
    {
        // Nothing is written through this stream.
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    // One byte past the limit is asked for, to tell a body of exactly the limit from a longer one.
    private int Allowed(int length) => (int)Math.Min(length, Math.Max(0, maximumBytes + 1 - _read));

    // Past the limit the stream ends for its reader: the bytes beyond it are never handed on.
    private int Counted(int read)
    {
        _read += read;
        return Exceeded ? 0 : read;
    }
}
