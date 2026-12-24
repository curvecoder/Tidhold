using System.IO.Compression;
using System.Text;

namespace Tidhold.Server.Tests.Authorization;

/// <summary>What a route answered to a probe, read as text so markers can be looked for, archives included.</summary>
internal sealed record ProbeAnswer(RouteProbe Probe, int Status, string Text)
{
    private static readonly TimeSpan StreamWindow = TimeSpan.FromSeconds(2);

    public static async Task<ProbeAnswer> SendAsync(HttpClient client, RouteProbe probe, Action<HttpRequestMessage> prepare, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod(probe.Method), new Uri(probe.Url, UriKind.Relative));
        if (probe.Body is not null)
        {
            request.Content = new ByteArrayContent(probe.Body);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(probe.ContentType ?? "application/octet-stream");
        }

        prepare(request);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var bytes = await ReadAsync(response, cancellationToken);
        var headers = string.Join('\n', response.Headers.Concat(response.Content.Headers).Select(header => $"{header.Key}: {string.Join(',', header.Value)}"));
        return new ProbeAnswer(probe, (int)response.StatusCode, headers + "\n" + Readable(bytes));
    }

    // An event stream never ends: what it sends within a short time is read, since an event could carry someone else's data.
    private static async Task<byte[]> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var window = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        window.CancelAfter(StreamWindow);
        var buffer = new MemoryStream();
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                await stream.CopyToAsync(buffer, window.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The window ended an event stream. What it sent so far is what the probe looks at.
            }
        }

        return buffer.ToArray();
    }

    /// <summary>Markers from <paramref name="markers"/> the answer shows although the request did not carry them.</summary>
    public IReadOnlyList<string> Revealed(IEnumerable<string> markers) =>
        [.. markers.Where(marker => Text.Contains(marker, StringComparison.Ordinal) && !Probe.Text.Contains(marker, StringComparison.Ordinal))];

    public bool Succeeded => Status is >= 200 and < 300;

    public override string ToString() => $"{Status} {Probe.Text}";

    // A folder download is a zip archive, so the names and contents of its entries are read as well.
    private static string Readable(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        if (bytes.Length < 4 || bytes[0] != (byte)'P' || bytes[1] != (byte)'K')
        {
            return text;
        }

        var builder = new StringBuilder(text);
        try
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                using var reader = new StreamReader(entry.Open());
                builder.Append('\n').Append(entry.FullName).Append(' ').Append(reader.ReadToEnd());
            }
        }
        catch (InvalidDataException)
        {
            // Bytes that only start like an archive are kept as the text above: a marker in them is still found there.
        }

        return builder.ToString();
    }
}
