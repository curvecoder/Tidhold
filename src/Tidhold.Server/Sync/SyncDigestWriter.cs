using System.Security.Cryptography;
using System.Text.Json;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>
/// Tells the content of a file by the SHA-256 of each of its blocks, one per line. A client that already has the same file, as
/// on the first synchronisation of two copies of one disk, then has nothing to download.
/// </summary>
internal static class SyncDigestWriter
{
    private static readonly byte[] NewLine = "\n"u8.ToArray();

    /// <summary>
    /// Writes what is read (its tag, its length and the length of a block), the blocks, then how many there were. Block by block,
    /// so that the client sees a large file go on, and stops at the first difference.
    /// </summary>
    public static async Task WriteAsync(Stream output, FileStream file, long blockBytes, int bufferBytes, CancellationToken cancellationToken)
    {
        await using (file.ConfigureAwait(false))
        {
            // From the open file: another one may have taken its name since.
            var tag = FileEntityTag.TextOf(new DateTimeOffset(File.GetLastWriteTimeUtc(file.SafeFileHandle), TimeSpan.Zero), file.Length);
            await WriteLineAsync(output, new { tag, size = file.Length, block = blockBytes }, cancellationToken).ConfigureAwait(false);
            var buffer = new byte[bufferBytes];
            var blocks = 0;
            while (await HashBlockAsync(file, blockBytes, buffer, cancellationToken).ConfigureAwait(false) is { } sha256)
            {
                await WriteLineAsync(output, new { sha256 }, cancellationToken).ConfigureAwait(false);
                blocks++;
            }

            await WriteLineAsync(output, new { complete = blocks }, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<string?> HashBlockAsync(FileStream file, long length, byte[] buffer, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var left = length;
        while (left > 0 && await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), cancellationToken).ConfigureAwait(false) is > 0 and var read)
        {
            hash.AppendData(buffer, 0, read);
            left -= read;
        }

        return left == length ? null : Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static async Task WriteLineAsync<T>(Stream output, T line, CancellationToken cancellationToken)
    {
        await JsonSerializer.SerializeAsync(output, line, JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false);
        await output.WriteAsync(NewLine, cancellationToken).ConfigureAwait(false);
        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
