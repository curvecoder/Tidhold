using System.Globalization;
using System.Text;
using System.Xml;

namespace Tidhold.Server.Dav;

/// <summary>Writes the XML answers of WebDAV, straight to the response (RFC 4918).</summary>
internal sealed class DavXml(int statusCode, Func<XmlWriter, Task> write) : IResult
{
    public const string Namespace = "DAV:";
    private const string Prefix = "d";
    private const string ContentType = "application/xml; charset=utf-8";

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = statusCode;
        httpContext.Response.ContentType = ContentType;
        var settings = new XmlWriterSettings { Async = true, Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) };
        var writer = XmlWriter.Create(httpContext.Response.Body, settings);
        await using (writer.ConfigureAwait(false))
        {
            await writer.WriteStartDocumentAsync().ConfigureAwait(false);
            await write(writer).ConfigureAwait(false);
            await writer.WriteEndDocumentAsync().ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
        }
    }

    /// <summary>A 207 answer describing each resource.</summary>
    public static DavXml Properties(IEnumerable<DavResource> resources) =>
        new(StatusCodes.Status207MultiStatus, async writer =>
        {
            await writer.WriteStartElementAsync(Prefix, "multistatus", Namespace).ConfigureAwait(false);
            foreach (var resource in resources)
            {
                await WriteResourceAsync(writer, resource).ConfigureAwait(false);
            }

            await writer.WriteEndElementAsync().ConfigureAwait(false);
        });

    /// <summary>A 207 answer setting every property asked: nothing is stored, but the clients that set file times go on.</summary>
    public static DavXml PropertiesSet(string href, IEnumerable<XmlQualifiedName> names) =>
        new(StatusCodes.Status207MultiStatus, async writer =>
        {
            await writer.WriteStartElementAsync(Prefix, "multistatus", Namespace).ConfigureAwait(false);
            await writer.WriteStartElementAsync(Prefix, "response", Namespace).ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "href", Namespace, href).ConfigureAwait(false);
            await writer.WriteStartElementAsync(Prefix, "propstat", Namespace).ConfigureAwait(false);
            await writer.WriteStartElementAsync(Prefix, "prop", Namespace).ConfigureAwait(false);
            foreach (var name in names)
            {
                await writer.WriteStartElementAsync(null, name.Name, name.Namespace).ConfigureAwait(false);
                await writer.WriteEndElementAsync().ConfigureAwait(false);
            }

            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "status", Namespace, "HTTP/1.1 200 OK").ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
        });

    /// <summary>The answer to LOCK: an exclusive write lock with its token, on the entry or on everything below a folder.</summary>
    public static DavXml Lock(int statusCode, DavLock taken) =>
        new(statusCode, async writer =>
        {
            await writer.WriteStartElementAsync(Prefix, "prop", Namespace).ConfigureAwait(false);
            await WriteLocksAsync(writer, [taken]).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
        });

    /// <summary>A 403 naming the WebDAV precondition the request broke, such as <c>propfind-finite-depth</c>.</summary>
    public static DavXml Refused(string precondition) =>
        new(StatusCodes.Status403Forbidden, async writer =>
        {
            await writer.WriteStartElementAsync(Prefix, "error", Namespace).ConfigureAwait(false);
            await writer.WriteStartElementAsync(Prefix, precondition, Namespace).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
        });

    private static async Task WriteResourceAsync(XmlWriter writer, DavResource resource)
    {
        await writer.WriteStartElementAsync(Prefix, "response", Namespace).ConfigureAwait(false);
        await writer.WriteElementStringAsync(Prefix, "href", Namespace, resource.Href).ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "propstat", Namespace).ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "prop", Namespace).ConfigureAwait(false);
        await writer.WriteElementStringAsync(Prefix, "displayname", Namespace, resource.Name).ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "resourcetype", Namespace).ConfigureAwait(false);
        if (resource.IsCollection)
        {
            await writer.WriteStartElementAsync(Prefix, "collection", Namespace).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
        }

        await writer.WriteEndElementAsync().ConfigureAwait(false);
        var modified = resource.ModifiedAt.ToUniversalTime();
        await writer.WriteElementStringAsync(Prefix, "getlastmodified", Namespace, modified.ToString("R", CultureInfo.InvariantCulture)).ConfigureAwait(false);
        await writer.WriteElementStringAsync(Prefix, "creationdate", Namespace, modified.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)).ConfigureAwait(false);
        await writer.WriteElementStringAsync(Prefix, "getetag", Namespace, resource.EntityTag).ConfigureAwait(false);
        if (resource.Length is { } length)
        {
            await writer.WriteElementStringAsync(Prefix, "getcontentlength", Namespace, length.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "getcontenttype", Namespace, "application/octet-stream").ConfigureAwait(false);
        }

        if (resource.Quota is { } quota)
        {
            await writer.WriteElementStringAsync(Prefix, "quota-used-bytes", Namespace, quota.UsedBytes.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "quota-available-bytes", Namespace, quota.AvailableBytes.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
        }

        await WriteLocksAsync(writer, resource.Locks).ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "supportedlock", Namespace).ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "lockentry", Namespace).ConfigureAwait(false);
        await WriteLockKindAsync(writer).ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteElementStringAsync(Prefix, "status", Namespace, "HTTP/1.1 200 OK").ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
    }

    private static async Task WriteLocksAsync(XmlWriter writer, IEnumerable<DavLock> locks)
    {
        await writer.WriteStartElementAsync(Prefix, "lockdiscovery", Namespace).ConfigureAwait(false);
        foreach (var held in locks)
        {
            await writer.WriteStartElementAsync(Prefix, "activelock", Namespace).ConfigureAwait(false);
            await WriteLockKindAsync(writer).ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "depth", Namespace, held.Infinite ? "infinity" : "0").ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "timeout", Namespace, string.Create(CultureInfo.InvariantCulture, $"Second-{(long)held.Remaining.TotalSeconds}")).ConfigureAwait(false);
            await writer.WriteStartElementAsync(Prefix, "locktoken", Namespace).ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "href", Namespace, held.Token).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteStartElementAsync(Prefix, "lockroot", Namespace).ConfigureAwait(false);
            await writer.WriteElementStringAsync(Prefix, "href", Namespace, held.RootHref).ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
            await writer.WriteEndElementAsync().ConfigureAwait(false);
        }

        await writer.WriteEndElementAsync().ConfigureAwait(false);
    }

    private static async Task WriteLockKindAsync(XmlWriter writer)
    {
        await writer.WriteStartElementAsync(Prefix, "lockscope", Namespace).ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "exclusive", Namespace).ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "locktype", Namespace).ConfigureAwait(false);
        await writer.WriteStartElementAsync(Prefix, "write", Namespace).ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
        await writer.WriteEndElementAsync().ConfigureAwait(false);
    }
}
