using System.Xml;
using System.Xml.Linq;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Remote;

/// <summary>Reads the answer to a <c>PROPFIND</c> of depth 1.</summary>
internal static class DavListing
{
    private static readonly XNamespace Dav = "DAV:";

    /// <summary>What a folder holds, without the folder itself.</summary>
    /// <param name="answer">The answer, a <c>multistatus</c> document.</param>
    /// <param name="folder">Path that was asked for, or empty for the top.</param>
    /// <param name="cancellationToken">Gives up the reading.</param>
    /// <exception cref="ServerUnavailableException">The answer is not the one of a WebDAV server.</exception>
    public static async Task<IReadOnlyList<KnownEntry>> ReadAsync(Stream answer, string folder, CancellationToken cancellationToken)
    {
        try
        {
            using var reader = XmlReader.Create(answer, new XmlReaderSettings { Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var document = await XDocument.LoadAsync(reader, LoadOptions.None, cancellationToken).ConfigureAwait(false);

            // The first answer is about the folder itself.
            return [.. document.Descendants(Dav + "response").Skip(1).Select(entry => Read(entry, folder)).OfType<KnownEntry>()];
        }
        catch (XmlException exception)
        {
            throw new ServerUnavailableException(ServerProblem.NotSupported, exception.Message);
        }
    }

    private static KnownEntry? Read(XElement response, string folder)
    {
        var address = (response.Element(Dav + "href")?.Value ?? string.Empty).TrimEnd('/');
        var name = Uri.UnescapeDataString(address[(address.LastIndexOf('/') + 1)..]);
        var path = folder.Length == 0 ? name : $"{folder}/{name}";
        return name.Length > 0 ? new KnownEntry(path, response.Descendants(Dav + "collection").Any()) : null;
    }
}
