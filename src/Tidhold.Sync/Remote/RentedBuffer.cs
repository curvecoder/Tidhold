using System.Buffers;

namespace Tidhold.Sync.Remote;

/// <summary>
/// A buffer to read a file with, taken from those the program already has. One of that size is never given back to the system
/// quickly: made again for each of thousands of small files, it would cost hundreds of megabytes (ADR 0074).
/// </summary>
/// <param name="length">How many bytes.</param>
internal sealed class RentedBuffer(int length) : IDisposable
{
    private readonly byte[] _bytes = ArrayPool<byte>.Shared.Rent(length);

    public Memory<byte> Memory => _bytes.AsMemory(0, length);

    public void Dispose() => ArrayPool<byte>.Shared.Return(_bytes);
}
