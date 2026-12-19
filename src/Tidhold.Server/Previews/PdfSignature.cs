namespace Tidhold.Server.Previews;

/// <summary>Recognises a PDF by its first bytes, so that a file named <c>.pdf</c> is never served inline as anything else.</summary>
internal static class PdfSignature
{
    private static readonly byte[] Signature = "%PDF-"u8.ToArray();

    public static async Task<bool> MatchesAsync(string path, CancellationToken cancellationToken)
    {
        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
        {
            var start = new byte[Signature.Length];
            var read = await stream.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            return read == Signature.Length && start.AsSpan().SequenceEqual(Signature);
        }
    }
}
