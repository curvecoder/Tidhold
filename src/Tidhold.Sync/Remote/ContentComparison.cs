using System.Security.Cryptography;
using System.Text.Json;

namespace Tidhold.Sync.Remote;

/// <summary>Reads a file along with the digests the server gives of its own, and stops at the first difference.</summary>
internal static class ContentComparison
{
    /// <summary>Returns the SHA-256 of the whole file when each block is the same, or null.</summary>
    /// <param name="answer">The digests, one JSON object per line.</param>
    /// <param name="tag">Version of the server the file is compared with.</param>
    /// <param name="file">The file of this computer.</param>
    /// <param name="bufferBytes">Bytes read at once.</param>
    /// <param name="limit">Told of each block, since a large file takes a while on both sides.</param>
    /// <param name="cancellationToken">Stops the comparison.</param>
    public static async Task<string?> ReadAsync(StreamReader answer, string tag, FileInfo file, int bufferBytes, IdleLimit limit, CancellationToken cancellationToken)
    {
        var first = await ReadLineAsync(answer, cancellationToken).ConfigureAwait(false);
        var block = first.GetProperty("block").GetInt64();
        if (!string.Equals(first.GetProperty("tag").GetString(), tag, StringComparison.Ordinal) || first.GetProperty("size").GetInt64() != file.Length || block < 1)
        {
            return null;
        }

        var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (stream.ConfigureAwait(false))
        {
            using var whole = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var rented = new RentedBuffer(bufferBytes);
            var buffer = rented.Memory;
            var count = 0;
            while (true)
            {
                var line = await ReadLineAsync(answer, cancellationToken).ConfigureAwait(false);
                limit.Reset();
                if (line.TryGetProperty("complete", out var blocks))
                {
                    var isAtEnd = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) == 0;
                    return isAtEnd && blocks.GetInt32() == count ? Convert.ToHexStringLower(whole.GetHashAndReset()) : null;
                }

                if (!string.Equals(line.GetProperty("sha256").GetString(), await HashBlockAsync(stream, block, buffer, whole, cancellationToken).ConfigureAwait(false), StringComparison.Ordinal))
                {
                    return null;
                }

                count++;
                limit.Reset();
            }
        }
    }

    // A cut answer has no last line, and proves nothing.
    private static async Task<JsonElement> ReadLineAsync(StreamReader answer, CancellationToken cancellationToken) =>
        JsonSerializer.Deserialize<JsonElement>(await answer.ReadLineAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty);

    private static async Task<string> HashBlockAsync(FileStream stream, long length, Memory<byte> buffer, IncrementalHash whole, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var left = length;
        while (left > 0 && await stream.ReadAsync(buffer[..(int)Math.Min(buffer.Length, left)], cancellationToken).ConfigureAwait(false) is > 0 and var read)
        {
            hash.AppendData(buffer.Span[..read]);
            whole.AppendData(buffer.Span[..read]);
            left -= read;
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
