using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using static Tidhold.Server.Calendars.PimXml;

namespace Tidhold.Server.Calendars;

/// <summary>OPTIONS, PROPFIND and GET on calendars and contacts (ADR 0045).</summary>
internal static class PimReadEndpoints
{
    /// <summary>Most properties one request may name. Clients name about twenty, and the protocols define about forty.</summary>
    private const int MostAskedProperties = 100;

    private const string AllowedMethods = "OPTIONS, GET, HEAD, PUT, DELETE, PROPFIND, PROPPATCH, REPORT";

    public static IResult Options(HttpContext context)
    {
        context.Response.Headers["DAV"] = "1, 3, calendar-access, addressbook";
        context.Response.Headers.Allow = AllowedMethods;
        return TypedResults.Ok();
    }

    /// <summary>The methods a calendar server does not serve here: locks, moves and copies.</summary>
    public static IResult NotAllowed(HttpContext context)
    {
        context.Response.Headers.Allow = AllowedMethods;
        return TypedResults.StatusCode(StatusCodes.Status405MethodNotAllowed);
    }

    /// <summary>Collections are made and deleted in the interface, where their name and sharing are chosen.</summary>
    public static IResult Refused() => Error(StatusCodes.Status403Forbidden, WebDav + "resource-must-be-null");

    public static async Task<IResult> PropfindAsync(
        HttpContext context, PimTargetResolver resolver, PimAccessReader access, PimObjectStore objects, TidholdDbContext database, IOptions<CalendarOptions> options)
    {
        // A whole tree in one answer could hold every event of the account (RFC 4918 9.1).
        var depth = context.Request.Headers["Depth"].ToString();
        if (string.Equals(depth, "infinity", StringComparison.OrdinalIgnoreCase))
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "propfind-finite-depth");
        }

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

        var reader = new PimPropertyReader(context, options.Value.MaximumObjectBytes);
        var asked = AskedProperties(body.Document?.Root);
        var children = !string.Equals(depth, "0", StringComparison.Ordinal);
        if (resolved.Target.ObjectName is { } name && resolved.Collection is { } opened)
        {
            var item = await objects.FindAsync(opened.Collection.Id, name, cancellationToken).ConfigureAwait(false);
            return item is null
                ? TypedResults.NotFound()
                : Multistatus([reader.Response(new ObjectResource(PimPaths.ObjectHref(context, opened.Collection.Kind, opened.Collection.Id, item.Name), opened.Collection.Kind, item), asked)]);
        }

        var resources = resolved switch
        {
            { Collection: { } collection } => CollectionAsync(context, collection, children, objects, cancellationToken),
            { Kind: { } kind } => HomeAsync(context, resolved.UserId, kind, children, access, cancellationToken),
            _ => PrincipalAsync(context, resolved.UserId, database, cancellationToken),
        };
        return Multistatus(Responses(resources, reader, asked, cancellationToken));
    }

    public static async Task<IResult> GetAsync(HttpContext context, PimTargetResolver resolver, PimObjectStore objects)
    {
        var cancellationToken = context.RequestAborted;
        if (await resolver.ResolveAsync(context, cancellationToken).ConfigureAwait(false) is not { Collection: { } opened, Target.ObjectName: { } name })
        {
            return TypedResults.NotFound();
        }

        var item = await objects.FindAsync(opened.Collection.Id, name, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return TypedResults.NotFound();
        }

        context.Response.Headers.ETag = PimObjectStore.TagOf(item.Revision).ToString();
        return TypedResults.Text(item.Data, PimPropertyReader.MediaTypeOf(opened.Collection.Kind));
    }

    /// <summary>
    /// The names inside <c>prop</c>, up to <see cref="MostAskedProperties"/>, since each object answers for each of them, or null for <c>allprop</c>, <c>propname</c> or no body at all.
    /// </summary>
    public static List<XName>? AskedProperties(XElement? root) =>
        root?.Element(WebDav + "prop") is { } prop ? [.. prop.Elements().Select(element => element.Name).Distinct().Take(MostAskedProperties)] : null;

    private static async IAsyncEnumerable<XElement> Responses(
        IAsyncEnumerable<PimResource> resources, PimPropertyReader reader, List<XName>? asked, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var resource in resources.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return reader.Response(resource, asked);
        }
    }

    private static async IAsyncEnumerable<PimResource> PrincipalAsync(
        HttpContext context, Guid userId, TidholdDbContext database, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var names = await database.Users.Where(user => user.Id == userId)
            .Select(user => new { user.DisplayName, user.UserName })
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);
        yield return new PrincipalResource(PimPaths.PrincipalHref(context), names.DisplayName.Length > 0 ? names.DisplayName : names.UserName ?? string.Empty);
    }

    private static async IAsyncEnumerable<PimResource> HomeAsync(
        HttpContext context, Guid userId, PimKind kind, bool children, PimAccessReader access, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return new HomeResource(PimPaths.HomeHref(context, kind), kind);
        if (!children)
        {
            yield break;
        }

        foreach (var opened in await access.ListAsync(userId, kind, cancellationToken).ConfigureAwait(false))
        {
            yield return new CollectionResource(PimPaths.CollectionHref(context, kind, opened.Collection.Id), opened);
        }
    }

    private static async IAsyncEnumerable<PimResource> CollectionAsync(
        HttpContext context, OpenedCollection opened, bool children, PimObjectStore objects, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var collection = opened.Collection;
        yield return new CollectionResource(PimPaths.CollectionHref(context, collection.Kind, collection.Id), opened);
        if (!children)
        {
            yield break;
        }

        await foreach (var item in objects.ListAsync(collection.Id).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return new ObjectResource(PimPaths.ObjectHref(context, collection.Kind, collection.Id, item.Name), collection.Kind, item);
        }
    }
}
