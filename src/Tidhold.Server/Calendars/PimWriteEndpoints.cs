using System.Xml.Linq;
using Microsoft.Extensions.Options;
using Tidhold.Server.Files;
using static Tidhold.Server.Calendars.PimXml;

namespace Tidhold.Server.Calendars;

/// <summary>PUT and DELETE of events, tasks and cards, and PROPPATCH of a collection (ADR 0045).</summary>
internal static class PimWriteEndpoints
{
    public static async Task<IResult> PutAsync(
        HttpContext context, PimTargetResolver resolver, PimObjectStore objects, StorageQuotaService quotas, IOptions<CalendarOptions> options)
    {
        var cancellationToken = context.RequestAborted;
        if (await resolver.ResolveAsync(context, cancellationToken).ConfigureAwait(false) is not { } resolved)
        {
            return TypedResults.NotFound();
        }

        if (resolved is not { Collection: { } opened, Target.ObjectName: { } name })
        {
            return PimReadEndpoints.NotAllowed(context);
        }

        if (!PimPaths.IsValidName(name))
        {
            return TypedResults.BadRequest();
        }

        if (!opened.MayWrite)
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "need-privileges");
        }

        var body = await PimRequestBody.ReadAsync(context.Request, options.Value.MaximumObjectBytes, cancellationToken).ConfigureAwait(false);
        if (body.Bytes is not { } bytes)
        {
            return TypedResults.StatusCode(body.RefusalStatus ?? StatusCodes.Status400BadRequest);
        }

        var kind = opened.Collection.Kind;
        var space = kind == PimKind.Calendar ? CalDav : CardDav;
        var text = PimRequestBody.Utf8Text(bytes);
        var parsed = Parse(kind, text, name);
        if (text is null || parsed.Facts is not { } facts)
        {
            return Error(StatusCodes.Status403Forbidden, space + (parsed.Refusal ?? NotValidOf(kind)));
        }

        // Events and cards count in the storage of the collection's owner, whoever writes them, as files of a share do.
        var owner = opened.Collection.OwnerId;
        var added = Math.Max(0, bytes.Length - await objects.SizeOfAsync(opened.Collection.Id, name, cancellationToken).ConfigureAwait(false));
        using var reservation = await quotas.ReserveAsync(owner, added, cancellationToken).ConfigureAwait(false);
        if (reservation.RemainingBytes < added)
        {
            return Error(StatusCodes.Status507InsufficientStorage, WebDav + "quota-not-exceeded");
        }

        var written = await objects.PutAsync(opened.Collection.Id, name, text, facts, WritePreconditions.Of(context.Request), cancellationToken)
            .ConfigureAwait(false);
        if (written.Tag is { } tag)
        {
            context.Response.Headers.ETag = tag.ToString();
            quotas.Added(owner, reservation, Math.Max(0, written.AddedBytes));
        }

        return AnswerOf(context, written.Outcome, opened.Collection, name);
    }

    // The answer a client expects for each way a PUT can end (RFC 4791 5.3.2, RFC 6352 6.3.2).
    private static IResult AnswerOf(HttpContext context, PimWriteOutcome outcome, PimCollection collection, string name) => outcome switch
    {
        PimWriteOutcome.Created => TypedResults.Created(PimPaths.ObjectHref(context, collection.Kind, collection.Id, name)),
        PimWriteOutcome.Replaced => TypedResults.NoContent(),
        PimWriteOutcome.UidConflict => Error(StatusCodes.Status403Forbidden, (collection.Kind == PimKind.Calendar ? CalDav : CardDav) + "no-uid-conflict"),
        PimWriteOutcome.CollectionFull => TypedResults.StatusCode(StatusCodes.Status507InsufficientStorage),
        _ => TypedResults.StatusCode(StatusCodes.Status412PreconditionFailed),
    };

    public static async Task<IResult> DeleteAsync(HttpContext context, PimTargetResolver resolver, PimObjectStore objects, StorageQuotaService quotas)
    {
        var cancellationToken = context.RequestAborted;
        if (await resolver.ResolveAsync(context, cancellationToken).ConfigureAwait(false) is not { } resolved)
        {
            return TypedResults.NotFound();
        }

        if (resolved is not { Collection: { } opened, Target.ObjectName: { } name })
        {
            return PimReadEndpoints.Refused();
        }

        if (!opened.MayWrite)
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "need-privileges");
        }

        var deleted = await objects.DeleteAsync(opened.Collection.Id, name, WritePreconditions.Of(context.Request), cancellationToken).ConfigureAwait(false);
        if (deleted.Outcome == PimWriteOutcome.Deleted)
        {
            // Counted down rather than measured again: a client that deletes many events would have the whole home read each time.
            quotas.Added(opened.Collection.OwnerId, QuotaReservation.Unlimited, deleted.AddedBytes);
        }

        return deleted.Outcome switch
        {
            PimWriteOutcome.Deleted => TypedResults.NoContent(),
            PimWriteOutcome.NotFound => TypedResults.NotFound(),
            _ => TypedResults.StatusCode(StatusCodes.Status412PreconditionFailed),
        };
    }

    /// <summary>
    /// Sets the name and the color of a collection, for its owner. Other properties clients set, such as an order or a
    /// description, are answered as set without being kept, as WebDAV does for file times, so that the client goes on.
    /// </summary>
    public static async Task<IResult> ProppatchAsync(HttpContext context, PimTargetResolver resolver, PimCollectionStore collections, IOptions<CalendarOptions> options)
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

        if (resolved is not { Collection: { } opened, Target.ObjectName: null } || body.Document?.Root is not { } root)
        {
            return Error(StatusCodes.Status403Forbidden, WebDav + "cannot-modify-protected-property");
        }

        var set = root.Elements(WebDav + "set").Elements(WebDav + "prop").Elements().ToList();
        var removed = root.Elements(WebDav + "remove").Elements(WebDav + "prop").Elements().Select(element => element.Name).ToList();
        var names = set.Select(element => element.Name).Concat(removed).ToList();
        var href = PimPaths.CollectionHref(context, opened.Collection.Kind, opened.Collection.Id);
        if (!opened.IsOwner)
        {
            return Multistatus([Answer(href, names, StatusCodes.Status403Forbidden)]);
        }

        var change = PimCollectionChange.Read(set, collections);
        if (change.Refused.Count > 0)
        {
            var failed = names.Except(change.Refused).ToList();
            var response = Answer(href, change.Refused, StatusCodes.Status403Forbidden);
            if (failed.Count > 0)
            {
                response.Add(Propstat(failed.Select(name => new XElement(name)), StatusCodes.Status424FailedDependency));
            }

            return Multistatus([response]);
        }

        await collections.ChangeAsync(resolved.UserId, opened.Collection.Id, change.Name, change.Color, cancellationToken).ConfigureAwait(false);
        return Multistatus([Answer(href, names, StatusCodes.Status200OK)]);
    }

    private static XElement Answer(string href, IEnumerable<XName> names, int statusCode) =>
        new(WebDav + "response", new XElement(WebDav + "href", href), Propstat(names.Select(name => new XElement(name)), statusCode));

    /// <summary>
    /// The facts of an object of this kind, or the precondition it breaks, with the checks every write applies: a device's
    /// <c>PUT</c> and an import from the interface.
    /// </summary>
    public static PimParseResult Parse(PimKind kind, string? text, string name)
    {
        if (text is null || !XmlCharacters.AreAllAllowed(text))
        {
            return PimParseResult.Refused(NotValidOf(kind));
        }

        var parsed = kind == PimKind.Calendar ? CalendarObjectParser.Parse(text) : VCardParser.Parse(text, name);
        return parsed.Facts is { Uid.Length: > PimConfiguration.StoredUidMaximumLength } ? PimParseResult.Refused(NotValidOf(kind)) : parsed;
    }

    private static string NotValidOf(PimKind kind) => kind == PimKind.Calendar ? CalendarObjectParser.NotValid : VCardParser.NotValid;
}
