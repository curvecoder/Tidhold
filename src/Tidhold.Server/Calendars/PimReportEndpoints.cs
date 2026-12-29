using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using static Tidhold.Server.Calendars.PimXml;

namespace Tidhold.Server.Calendars;

/// <summary>
/// The REPORT requests clients read collections with (ADR 0045): the multigets, the calendar and address book queries, and
/// the changes since a sync token (RFC 6578).
/// </summary>
internal static class PimReportEndpoints
{
    private const string SyncTokenPrefix = "urn:tidhold:sync:";

    private static readonly XName CalendarMultiget = CalDav + "calendar-multiget";
    private static readonly XName CalendarQuery = CalDav + "calendar-query";
    private static readonly XName CardMultiget = CardDav + "addressbook-multiget";
    private static readonly XName CardQuery = CardDav + "addressbook-query";
    private static readonly XName SyncCollection = WebDav + "sync-collection";

    public static async Task<IResult> ReportAsync(HttpContext context, PimTargetResolver resolver, PimObjectStore objects, IOptions<CalendarOptions> options)
    {
        var cancellationToken = context.RequestAborted;
        var body = await PimRequestBody.ReadXmlAsync(context.Request, options.Value.MaximumRequestBytes, cancellationToken).ConfigureAwait(false);
        if (body.RefusalStatus is { } refusal)
        {
            return TypedResults.StatusCode(refusal);
        }

        if (await resolver.ResolveAsync(context, cancellationToken).ConfigureAwait(false) is not { } resolved)
        {
            return TypedResults.NotFound();
        }

        if (body.Document?.Root is not { } root)
        {
            return TypedResults.BadRequest();
        }

        if (resolved is not { Collection: { } opened, Target.ObjectName: null })
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "supported-report");
        }

        var isCalendar = opened.Collection.Kind == PimKind.Calendar;
        if (!TryReadCardVersion(root, isCalendar, out var cardVersion))
        {
            return Error(StatusCodes.Status403Forbidden, CardDav + VCardParser.NotSupported);
        }

        var reader = new PimPropertyReader(context, options.Value.MaximumObjectBytes);
        var report = new PimReport(context, opened, objects, reader, PimReadEndpoints.AskedProperties(root), options.Value.ObjectsPerRead, cardVersion);
        return root.Name switch
        {
            _ when root.Name == (isCalendar ? CalendarMultiget : CardMultiget) => Multiget(report, root, options.Value.MaximumMultigetHrefs),
            _ when root.Name == CalendarQuery && isCalendar => CalendarQueryOf(report, root),
            _ when root.Name == CardQuery && !isCalendar => CardQueryOf(report, root),
            _ when root.Name == SyncCollection => await SyncAsync(report, root, options.Value.MaximumSyncResults, cancellationToken).ConfigureAwait(false),
            _ => Error(StatusCodes.Status403Forbidden, WebDav + "supported-report"),
        };
    }

    private static IResult Multiget(PimReport report, XElement root, int maximumHrefs)
    {
        var hrefs = root.Elements(WebDav + "href").Select(href => href.Value).ToList();
        if (hrefs.Count > maximumHrefs)
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "number-of-matches-within-limits");
        }

        var collection = report.Opened.Collection;
        var names = hrefs.Select(href => PimPaths.TargetOf(report.Context, href) is { ObjectName: { } name } target
                && target.CollectionId == collection.Id
                && target.Kind == collection.Kind
                ? name
                : null)
            .ToList();
        return Multistatus(report.Batched(hrefs.Zip(names, (href, name) => (Href: href, Name: name)).ToList(), entry => entry.Name, Answer));
    }

    // An object asked is answered with its properties, and anything else with 404 under the href the client sent.
    private static XElement Answer(PimReport report, (string Href, string? Name) asked, Dictionary<string, PimObject> found)
    {
        var (href, name) = asked;
        if (name is null)
        {
            return StatusResponse(href, StatusCodes.Status404NotFound);
        }

        return found.TryGetValue(name, out var item) ? report.Response(item) : StatusResponse(report.Href(name), StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// The objects of one component whose stored bounds may overlap the time range. A repeating event has no end bound, so
    /// it is answered for any range after its start: clients expand repetitions themselves and drop what does not fall in.
    /// Filters on properties are not applied, which can only answer more objects than asked, never fewer.
    /// </summary>
    private static IResult CalendarQueryOf(PimReport report, XElement root)
    {
        var calendar = root.Element(CalDav + "filter")?.Elements(CalDav + "comp-filter").FirstOrDefault(filter => NameOf(filter) is "VCALENDAR");
        var component = calendar?.Elements(CalDav + "comp-filter").FirstOrDefault();
        var range = component?.Element(CalDav + "time-range");
        if (!TryReadTime(range?.Attribute("start")?.Value, out var start) || !TryReadTime(range?.Attribute("end")?.Value, out var end))
        {
            return Error(StatusCodes.Status403Forbidden, CalDav + "valid-filter");
        }

        var name = component is null ? null : NameOf(component);
        var isAbsent = component?.Element(CalDav + "is-not-defined") is not null;
        return Multistatus(report.Responses(report.Objects.QueryAsync(report.Opened.Collection.Id, isAbsent ? null : name, isAbsent ? name : null, start, end)));
    }

    private static IResult CardQueryOf(PimReport report, XElement root)
    {
        var asked = root.Element(CardDav + "filter");
        if (PimCardFilter.IsTooLong(asked))
        {
            return Error(StatusCodes.Status403Forbidden, CardDav + "supported-filter");
        }

        var filter = PimCardFilter.Read(asked);
        return Multistatus(report.Responses(Matching(report.Objects.ListAsync(report.Opened.Collection.Id), filter, report.Context.RequestAborted)));
    }

    /// <summary>
    /// The changes since the token, or every object for an empty token, at most <paramref name="maximumResults"/> or the
    /// limit the client gives. A longer list is cut: the answer then holds a 507 for the collection itself, and its token
    /// leads to the rest (RFC 6578 3.6).
    /// </summary>
    private static async Task<IResult> SyncAsync(PimReport report, XElement root, int maximumResults, CancellationToken cancellationToken)
    {
        var collection = report.Opened.Collection;
        var token = root.Element(WebDav + "sync-token")?.Value.Trim() ?? string.Empty;
        var start = token.Length == 0 ? new SyncStart(0, null) : StartOf(token, collection);
        if (start is null)
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "valid-sync-token");
        }

        if (!TryReadLimit(root, out var limit))
        {
            return TypedResults.BadRequest();
        }

        var page = await report.Objects.ChangesAsync(collection.Id, start.Since, start.RemovalsSince, Math.Min(limit ?? maximumResults, maximumResults), cancellationToken)
            .ConfigureAwait(false);
        if (page is null)
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "valid-sync-token");
        }

        var answers = report.Batched(page.Changes, change => change.Removed ? null : change.Name, ChangeAnswer);
        if (page.Truncated)
        {
            var collectionHref = PimPaths.CollectionHref(report.Context, collection.Kind, collection.Id);
            answers = answers.Append(StatusResponse(collectionHref, StatusCodes.Status507InsufficientStorage));
        }

        return Multistatus(answers, () => PimPropertyReader.SyncTokenOf(collection.Id, page));
    }

    // A removed name, or an object deleted since its change was read, is answered 404.
    private static XElement ChangeAnswer(PimReport report, PimChange change, Dictionary<string, PimObject> found) =>
        !change.Removed && found.TryGetValue(change.Name, out var item) ? report.Response(item) : StatusResponse(report.Href(change.Name), StatusCodes.Status404NotFound);

    // The DAV:limit of the client, a positive DAV:nresults (RFC 5323 5.17), or null when it gives none. False when it is not one.
    private static bool TryReadLimit(XElement root, out int? limit)
    {
        limit = null;
        if (root.Element(WebDav + "limit")?.Element(WebDav + "nresults") is not { } results)
        {
            return true;
        }

        if (!int.TryParse(results.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1)
        {
            return false;
        }

        limit = count;
        return true;
    }

    // Where a token goes on from. It must be one of this collection, no newer than its revision, and the removals its client
    // does not know yet must all be remembered.
    private static SyncStart? StartOf(string token, PimCollection collection)
    {
        var expected = SyncTokenPrefix + collection.Id.ToString("N", CultureInfo.InvariantCulture) + ":";
        if (!token.StartsWith(expected, StringComparison.Ordinal))
        {
            return null;
        }

        var parts = token[expected.Length..].Split('-', 2);
        if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
            || !long.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var began))
        {
            return null;
        }

        var removalsSince = Math.Max(revision, began);
        return removalsSince <= collection.Revision && removalsSince >= collection.PrunedRevision ? new SyncStart(revision, removalsSince) : null;
    }

    private sealed record SyncStart(long Since, long? RemovalsSince);

    /// <summary>
    /// The vCard version the client names on <c>address-data</c>, or null when it names none: cards are then answered as
    /// stored, in their own version. False when it asks for a media type or a version the server does not store
    /// (RFC 6352 8.6, 8.7).
    /// </summary>
    private static bool TryReadCardVersion(XElement root, bool isCalendar, out string? version)
    {
        version = null;
        if (isCalendar || root.Element(WebDav + "prop")?.Element(PimPropertyReader.CardData) is not { } asked)
        {
            return true;
        }

        var contentType = asked.Attribute("content-type")?.Value.Trim();
        version = asked.Attribute("version")?.Value.Trim();
        return (contentType is null || string.Equals(contentType, VCardParser.MediaType, StringComparison.OrdinalIgnoreCase))
            && (version is null || VCardParser.Versions.Contains(version, StringComparer.Ordinal));
    }

    private static string? NameOf(XElement filter) => filter.Attribute("name")?.Value.ToUpperInvariant();

    // A missing bound is open (RFC 4791 9.9). A bound is a UTC date-time such as 20261201T000000Z.
    private static bool TryReadTime(string? text, out long? ticks)
    {
        ticks = null;
        if (text is null)
        {
            return true;
        }

        if (!DateTime.TryParseExact(text, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time))
        {
            return false;
        }

        ticks = time.Ticks;
        return true;
    }

    private static async IAsyncEnumerable<PimObject> Matching(IAsyncEnumerable<PimObject> cards, PimCardFilter filter, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var card in cards.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (filter.Matches(VCardParser.Properties(card.Data)))
            {
                yield return card;
            }
        }
    }

    /// <summary>The collection a report reads, and how it answers each object.</summary>
    /// <param name="CardVersion">The vCard version the client asked for, or null to answer each card as stored.</param>
    private sealed record PimReport(
        HttpContext Context, OpenedCollection Opened, PimObjectStore Objects, PimPropertyReader Reader, List<XName>? Asked, int ObjectsPerRead, string? CardVersion)
    {
        public string Href(string name) => PimPaths.ObjectHref(Context, Opened.Collection.Kind, Opened.Collection.Id, name);

        /// <summary>
        /// The answer for one object. Cards are never converted between vCard versions, so a card stored in another version
        /// than the one asked is answered 415 with <c>supported-address-data-conversion</c>, as RFC 6352 5.1.1 asks, and the
        /// client still gets the cards it can read.
        /// </summary>
        public XElement Response(PimObject item)
        {
            var href = Href(item.Name);
            if (CardVersion is { } asked && item.Data is { Length: > 0 } data && !string.Equals(VCardParser.VersionOf(data), asked, StringComparison.Ordinal))
            {
                var refused = StatusResponse(href, StatusCodes.Status415UnsupportedMediaType);
                refused.Add(new XElement(WebDav + "error", new XElement(CardDav + "supported-address-data-conversion")));
                return refused;
            }

            return Reader.Response(new ObjectResource(href, Opened.Collection.Kind, item), Asked);
        }

        /// <summary>
        /// The answers to <paramref name="entries"/>, in their order, reading the objects they name by batches of
        /// <see cref="ObjectsPerRead"/>: a report never holds more objects than that at once. Their text is read only when the
        /// client asked for it.
        /// </summary>
        public async IAsyncEnumerable<XElement> Batched<T>(IReadOnlyList<T> entries, Func<T, string?> nameOf, Func<PimReport, T, Dictionary<string, PimObject>, XElement> answer)
        {
            var withData = Asked is { } asked && (asked.Contains(PimPropertyReader.CalendarData) || asked.Contains(PimPropertyReader.CardData));
            foreach (var batch in entries.Chunk(ObjectsPerRead))
            {
                var names = batch.Select(nameOf).OfType<string>().ToList();
                var found = names.Count == 0
                    ? new Dictionary<string, PimObject>(StringComparer.Ordinal)
                    : await Objects.FindManyAsync(Opened.Collection.Id, names, withData, Context.RequestAborted).ConfigureAwait(false);
                foreach (var entry in batch)
                {
                    yield return answer(this, entry, found);
                }
            }
        }

        public async IAsyncEnumerable<XElement> Responses(IAsyncEnumerable<PimObject> items)
        {
            await foreach (var item in items.WithCancellation(Context.RequestAborted).ConfigureAwait(false))
            {
                yield return Response(item);
            }
        }
    }
}
