namespace Tidhold.Server.Previews;

/// <summary>Recognises a WebP image by its header (<c>RIFF</c>, a length, <c>WEBP</c>), so the cache only serves thumbnails.</summary>
internal static class WebPSignature
{
    private const int HeaderBytes = 12;
    private const int FormatOffset = 8;

    private static readonly byte[] Container = "RIFF"u8.ToArray();
    private static readonly byte[] Format = "WEBP"u8.ToArray();

    public static async Task<bool> MatchesAsync(string path, CancellationToken cancellationToken)
    {
        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
        {
            var header = new byte[HeaderBytes];
            var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            return read == HeaderBytes
                && header.AsSpan(0, Container.Length).SequenceEqual(Container)
                && header.AsSpan(FormatOffset, Format.Length).SequenceEqual(Format);
        }
    }
}
