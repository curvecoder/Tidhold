using System.Xml;

namespace Tidhold.Server.Dav;

/// <summary>Reads the XML bodies WebDAV clients send, refusing document types so that no entity is ever resolved.</summary>
internal static class DavRequestBody
{
    /// <summary>The names of the properties a PROPPATCH sets or removes, or null when the body is not such a document.</summary>
    public static async Task<List<XmlQualifiedName>?> PropertyNamesAsync(Stream body, CancellationToken cancellationToken)
    {
        var settings = new XmlReaderSettings { Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true };
        var names = new List<XmlQualifiedName>();
        try
        {
            using var reader = XmlReader.Create(body, settings);
            var propDepth = -1;
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == propDepth)
                {
                    propDepth = -1;
                }
                else if (reader.NodeType == XmlNodeType.Element && propDepth >= 0 && reader.Depth == propDepth + 1)
                {
                    names.Add(new XmlQualifiedName(reader.LocalName, reader.NamespaceURI));
                }
                else if (reader.NodeType == XmlNodeType.Element && IsProp(reader) && !reader.IsEmptyElement)
                {
                    propDepth = reader.Depth;
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or ArgumentOutOfRangeException)
        {
            // A malformed body, or one with a document type, is the client's mistake: the request is refused with 400.
            // .NET's asynchronous reader throws ArgumentOutOfRangeException instead of XmlException on some invalid bytes
            // in the XML declaration (found by AFL++, fuzz/findings/dav-xml).
            return null;
        }

        return names;
    }

    private static bool IsProp(XmlReader reader) =>
        string.Equals(reader.LocalName, "prop", StringComparison.Ordinal) && string.Equals(reader.NamespaceURI, DavXml.Namespace, StringComparison.Ordinal);
}
