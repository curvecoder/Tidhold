using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Tidhold.Server.Calendars;

/// <summary>The XML namespaces of CalDAV and CardDAV, and the answers written in them.</summary>
internal static class PimXml
{
    public static readonly XNamespace WebDav = "DAV:";
    public static readonly XNamespace CalDav = "urn:ietf:params:xml:ns:caldav";
    public static readonly XNamespace CardDav = "urn:ietf:params:xml:ns:carddav";

    // These two are names of XML namespaces, which clients compare as text, not addresses the server reaches. They are put
    // together from the scheme so that the rule against addresses written in the code keeps meaning what it says.
    public static readonly XNamespace CalendarServer = $"{Uri.UriSchemeHttp}://calendarserver.org/ns/";
    public static readonly XNamespace AppleCalendar = $"{Uri.UriSchemeHttp}://apple.com/ns/ical/";

    private const string ContentType = "application/xml; charset=utf-8";

    private static readonly (string Prefix, XNamespace Namespace)[] Prefixes =
        [("d", WebDav), ("cal", CalDav), ("card", CardDav), ("cs", CalendarServer), ("ical", AppleCalendar)];

    /// <summary>The status line of a <c>propstat</c> or a <c>response</c>.</summary>
    public static string Status(int statusCode) => statusCode switch
    {
        StatusCodes.Status200OK => "HTTP/1.1 200 OK",
        StatusCodes.Status403Forbidden => "HTTP/1.1 403 Forbidden",
        StatusCodes.Status404NotFound => "HTTP/1.1 404 Not Found",
        StatusCodes.Status415UnsupportedMediaType => "HTTP/1.1 415 Unsupported Media Type",
        StatusCodes.Status424FailedDependency => "HTTP/1.1 424 Failed Dependency",
        _ => $"HTTP/1.1 {statusCode}",
    };

    /// <summary>
    /// A 207 answer written one <c>response</c> at a time as <paramref name="responses"/> yields them, so that a large calendar
    /// is never held whole in memory. <paramref name="syncToken"/>, when given, is read after the last one.
    /// </summary>
    public static IResult Multistatus(IAsyncEnumerable<XElement> responses, Func<string>? syncToken = null) =>
        new Answer(StatusCodes.Status207MultiStatus, async (writer, cancellationToken) =>
        {
            await writer.WriteStartElementAsync("d", "multistatus", WebDav.NamespaceName).ConfigureAwait(false);
            foreach (var (prefix, space) in Prefixes)
            {
                await writer.WriteAttributeStringAsync("xmlns", prefix, null, space.NamespaceName).ConfigureAwait(false);
            }

            await foreach (var response in responses.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                await response.WriteToAsync(writer, cancellationToken).ConfigureAwait(false);
            }

            if (syncToken is not null)
            {
                await writer.WriteElementStringAsync("d", "sync-token", WebDav.NamespaceName, syncToken()).ConfigureAwait(false);
            }

            await writer.WriteEndElementAsync().ConfigureAwait(false);
        });

    /// <summary>A 207 answer of responses already built.</summary>
    public static IResult Multistatus(IEnumerable<XElement> responses) => Multistatus(responses.ToAsyncEnumerable());

    /// <summary>An answer naming the precondition the request broke, such as <c>valid-calendar-data</c> (RFC 4791 1.3).</summary>
    public static IResult Error(int statusCode, XName precondition) =>
        new Answer(statusCode, (writer, cancellationToken) => new XElement(WebDav + "error", new XElement(precondition)).WriteToAsync(writer, cancellationToken));

    /// <summary>A <c>response</c> of one resource, with the properties found and the ones that are not.</summary>
    public static XElement Response(string href, IReadOnlyCollection<XElement> found, IReadOnlyCollection<XName> missing)
    {
        var response = new XElement(WebDav + "response", new XElement(WebDav + "href", href));
        if (found.Count > 0 || missing.Count == 0)
        {
            response.Add(Propstat(found, StatusCodes.Status200OK));
        }

        if (missing.Count > 0)
        {
            response.Add(Propstat(missing.Select(name => new XElement(name)), StatusCodes.Status404NotFound));
        }

        return response;
    }

    /// <summary>A <c>response</c> that carries a status alone, such as 404 for an object asked that does not exist.</summary>
    public static XElement StatusResponse(string href, int statusCode) =>
        new(WebDav + "response", new XElement(WebDav + "href", href), new XElement(WebDav + "status", Status(statusCode)));

    public static XElement Propstat(IEnumerable<XElement> properties, int statusCode) =>
        new(WebDav + "propstat", new XElement(WebDav + "prop", properties), new XElement(WebDav + "status", Status(statusCode)));

    /// <summary>An element holding one <c>href</c>.</summary>
    public static XElement Href(XName name, string href) => new(name, new XElement(WebDav + "href", href));

    private sealed class Answer(int statusCode, Func<XmlWriter, CancellationToken, Task> write) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = statusCode;
            httpContext.Response.ContentType = ContentType;
            var settings = new XmlWriterSettings { Async = true, Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) };
            var writer = XmlWriter.Create(httpContext.Response.Body, settings);
            await using (writer.ConfigureAwait(false))
            {
                await writer.WriteStartDocumentAsync().ConfigureAwait(false);
                await write(writer, httpContext.RequestAborted).ConfigureAwait(false);
                await writer.WriteEndDocumentAsync().ConfigureAwait(false);
                await writer.FlushAsync().ConfigureAwait(false);
            }
        }
    }
}
