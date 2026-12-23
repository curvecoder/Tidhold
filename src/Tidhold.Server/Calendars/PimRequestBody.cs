using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Tidhold.Server.Calendars;

/// <summary>A body read whole, or the status that refuses it.</summary>
internal sealed record PimBody(byte[]? Bytes, int? RefusalStatus)
{
    public static PimBody Refused(int statusCode) => new(null, statusCode);
}

/// <summary>An XML body read, empty when the client sent none, or the status that refuses it.</summary>
internal sealed record PimXmlBody(XDocument? Document, int? RefusalStatus);

/// <summary>
/// Reads the bodies clients send to calendars and contacts: never more than a setting allows, and XML without a document
/// type, so that no entity is ever resolved and no external file is ever read.
/// </summary>
internal static class PimRequestBody
{
    /// <summary>
    /// Deepest nesting of elements a body may hold. The deepest body clients send, a calendar query on the parameter of a
    /// property of an alarm, nests about ten elements. LINQ to XML reads the text of an element recursively, so a body nested
    /// a hundred thousand times would overflow the stack of the process, which no handler can catch: it is refused before it
    /// is loaded.
    /// </summary>
    public const int MaximumDepth = 32;

    /// <summary>The body, up to <paramref name="maximumBytes"/>. One byte more refuses it with 413.</summary>
    public static async Task<PimBody> ReadAsync(HttpRequest request, int maximumBytes, CancellationToken cancellationToken)
    {
        if (request.ContentLength > maximumBytes)
        {
            return PimBody.Refused(StatusCodes.Status413PayloadTooLarge);
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maximumBytes)
            {
                return PimBody.Refused(StatusCodes.Status413PayloadTooLarge);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return new PimBody(buffer.ToArray(), null);
    }

    /// <summary>The body as UTF-8 text, or null when it is not.</summary>
    public static string? Utf8Text(byte[] bytes)
    {
        try
        {
            var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
        }
        catch (DecoderFallbackException)
        {
            // Bytes that are not UTF-8 cannot be iCalendar or vCard text, which RFC 5545 and RFC 6350 write in UTF-8: the
            // caller refuses the object with the precondition of its kind.
            return null;
        }
    }

    /// <summary>
    /// The XML body, null when it is empty, or 400 when it is not well-formed XML, declares a document type or nests deeper
    /// than <see cref="MaximumDepth"/>.
    /// </summary>
    public static async Task<PimXmlBody> ReadXmlAsync(HttpRequest request, int maximumBytes, CancellationToken cancellationToken)
    {
        var body = await ReadAsync(request, maximumBytes, cancellationToken).ConfigureAwait(false);
        if (body.Bytes is not { } bytes)
        {
            return new PimXmlBody(null, body.RefusalStatus);
        }

        return ParseXml(bytes, maximumBytes);
    }

    /// <summary>The XML document <paramref name="bytes"/> hold, as <see cref="ReadXmlAsync"/> reads a body.</summary>
    public static PimXmlBody ParseXml(byte[] bytes, int maximumBytes)
    {
        if (bytes.All(value => value is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t'))
        {
            return new PimXmlBody(null, null);
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            MaxCharactersInDocument = maximumBytes,
        };
        try
        {
            if (!IsShallow(bytes, settings))
            {
                return new PimXmlBody(null, StatusCodes.Status400BadRequest);
            }

            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            return new PimXmlBody(XDocument.Load(reader, LoadOptions.None), null);
        }
        catch (Exception exception) when (exception is XmlException or ArgumentOutOfRangeException)
        {
            // A malformed body, or one with a document type, is the client's mistake: the request is refused with 400.
            // .NET's reader throws ArgumentOutOfRangeException instead of XmlException on some invalid bytes in the XML
            // declaration (found by AFL++, fuzz/findings/dav-xml).
            return new PimXmlBody(null, StatusCodes.Status400BadRequest);
        }
    }

    // A first pass with the reader alone, which keeps no tree and recurses nowhere, stops at the first element too deep.
    private static bool IsShallow(byte[] bytes, XmlReaderSettings settings)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = XmlReader.Create(stream, settings);
        while (reader.Read())
        {
            if (reader.Depth > MaximumDepth)
            {
                return false;
            }
        }

        return true;
    }
}
