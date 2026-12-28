using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>Why an import was refused as a whole, before anything was stored.</summary>
internal enum PimImportRefusal
{
    NotFound,
    ReadOnly,
    FileTooLarge,
    TooManyObjects,
    TextTooLong,
    NotUtf8,
    Empty,
}

/// <summary>An import refused as a whole, with the kind of the collection for the message, or the report of what it stored.</summary>
internal sealed record PimImportResult(PimImportRefusal? Refusal, PimKind Kind, ImportReport? Report);

/// <summary>
/// Imports an <c>.ics</c> or a <c>.vcf</c> file into a calendar or an address book the caller may write. Each object passes
/// the checks of a device's write, and counts in the storage of the collection's owner and in its limit of objects.
/// </summary>
internal sealed class PimImporter(
    TidholdDbContext database, PimAccessReader access, PimImportWriter writer, StorageQuotaService quotas, IOptions<CalendarOptions> options)
{
    /// <summary>
    /// Most refused objects the report names, with their reason. The others are counted: a file refused whole for one
    /// systematic fault would otherwise fill the page with the same line.
    /// </summary>
    public const int ListedRefusals = 20;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async Task<PimImportResult> ImportAsync(Guid userId, Guid collectionId, Stream body, long? contentLength, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var kind = await database.PimCollections.AsNoTracking()
            .Where(collection => collection.Id == collectionId && collection.DeletedAt == null)
            .Select(collection => (PimKind?)collection.Kind)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var opened = kind is { } known ? await access.OpenAsync(userId, known, collectionId, cancellationToken).ConfigureAwait(false) : null;
        if (opened is null)
        {
            return Refused(PimImportRefusal.NotFound, PimKind.Calendar);
        }

        var collection = opened.Collection;
        if (!opened.MayWrite)
        {
            return Refused(PimImportRefusal.ReadOnly, collection.Kind);
        }

        if (contentLength > limits.MaximumImportBytes)
        {
            return Refused(PimImportRefusal.FileTooLarge, collection.Kind);
        }

        var (split, refusal) = await SplitAsync(body, collection.Kind, limits, cancellationToken).ConfigureAwait(false);
        if (refusal is { } refused)
        {
            return Refused(refused, collection.Kind);
        }

        var checkedFile = Check(split, collection.Kind, limits.MaximumObjectBytes);
        var needed = checkedFile.Objects.Sum(item => item.Bytes);
        using var reservation = await quotas.ReserveAsync(collection.OwnerId, needed, cancellationToken).ConfigureAwait(false);
        var outcome = await writer.WriteAsync(collection.Id, checkedFile.Objects, reservation.RemainingBytes, cancellationToken).ConfigureAwait(false);
        quotas.Added(collection.OwnerId, reservation, Math.Max(0, outcome.AddedBytes));
        return new PimImportResult(null, collection.Kind, ReportOf(outcome, [.. checkedFile.RefusedObjects.Concat(outcome.Occurrences.Select(item => new ImportRefusal(item.Position, item.Label, PimImportReasons.OccurrenceOnly))).OrderBy(refusal => refusal.Position)]));
    }

    private static PimImportResult Refused(PimImportRefusal refusal, PimKind kind) => new(refusal, kind, null);

    // The file is read once, line by line, through a stream that stops one byte past the limit.
    private static async Task<(PimFileSplit Split, PimImportRefusal? Refusal)> SplitAsync(Stream body, PimKind kind, CalendarOptions limits, CancellationToken cancellationToken)
    {
        var limited = new LengthLimitedReadStream(body, limits.MaximumImportBytes);
        await using (limited.ConfigureAwait(false))
        {
            using var reader = new StreamReader(limited, StrictUtf8, detectEncodingFromByteOrderMarks: false, bufferSize: 16384, leaveOpen: true);
            PimFileSplit split;
            try
            {
                split = await PimFileSplitter.SplitAsync(reader, kind, limits.ImportLimits(), cancellationToken).ConfigureAwait(false);
            }
            catch (DecoderFallbackException)
            {
                // iCalendar and vCard are UTF-8 text (RFC 5545 3.1.4, RFC 6350 3.1). A file in another encoding, such as an old
                // export in Windows-1252, is refused whole with a message that says how to fix it, rather than stored garbled.
                return (new PimFileSplit([], false), PimImportRefusal.NotUtf8);
            }

            return (split, RefusalOf(split, limited.Exceeded));
        }
    }

    private static PimImportRefusal? RefusalOf(PimFileSplit split, bool tooLarge)
    {
        if (tooLarge)
        {
            return PimImportRefusal.FileTooLarge;
        }

        if (split.TooMany)
        {
            return PimImportRefusal.TooManyObjects;
        }

        if (split.TooLong)
        {
            return PimImportRefusal.TextTooLong;
        }

        return split.Parts.Count == 0 ? PimImportRefusal.Empty : null;
    }

    // Each object passes the checks of a device's PUT. A card whose UID an earlier card of the file has is refused: two
    // cards of one address book cannot share a UID.
    private static PimCheckedFile Check(PimFileSplit split, PimKind kind, int maximumObjectBytes)
    {
        var objects = new List<PimImportObject>();
        var refused = new List<ImportRefusal>();
        var uids = new HashSet<string>(StringComparer.Ordinal);
        var extension = kind == PimKind.Calendar ? ".ics" : ".vcf";
        foreach (var part in split.Parts)
        {
            var name = $"{Guid.NewGuid():N}{extension}";
            var (item, reason) = Read(part, kind, name, maximumObjectBytes);
            if (item is not null && !uids.Add(item.Facts.Uid))
            {
                (item, reason) = (null, PimImportReasons.DuplicateUid);
            }

            if (item is not null)
            {
                objects.Add(item);
            }
            else
            {
                refused.Add(new ImportRefusal(part.Position, part.Label, reason ?? PimImportReasons.NotValid));
            }
        }

        return new PimCheckedFile(objects, refused);
    }

    // The object ready to store, or the reason it is refused.
    private static (PimImportObject? Item, string? Reason) Read(PimFilePart part, PimKind kind, string name, int maximumObjectBytes)
    {
        if (part.Text is not { } written)
        {
            return (null, part.Refusal);
        }

        // Some programs export control characters. An event is worth more than a character nobody sees, so only that one goes.
        var text = XmlCharacters.Keep(written);

        var bytes = Encoding.UTF8.GetByteCount(text);
        if (bytes > maximumObjectBytes)
        {
            return (null, PimImportReasons.TooLarge);
        }

        var parsed = PimWriteEndpoints.Parse(kind, text, name);
        return parsed.Facts is { } facts ? (new PimImportObject(name, text, facts, bytes, part.Position, part.Label), null) : (null, ReasonOf(parsed.Refusal));
    }

    private static string ReasonOf(string? precondition) => precondition switch
    {
        CalendarObjectParser.UnsupportedComponent => PimImportReasons.UnsupportedComponent,
        VCardParser.NotSupported => PimImportReasons.UnsupportedVersion,
        _ => PimImportReasons.NotValid,
    };

    private static ImportReport ReportOf(PimImportOutcome outcome, List<ImportRefusal> refused) => new(
        outcome.Imported,
        outcome.Updated,
        outcome.Unchanged,
        refused.Count,
        [.. refused.Take(ListedRefusals)],
        outcome.Stop switch
        {
            PimImportStop.CollectionFull => ImportStops.CollectionFull,
            PimImportStop.Quota => ImportStops.Quota,
            _ => null,
        },
        outcome.NotImported);

    private sealed record PimCheckedFile(List<PimImportObject> Objects, List<ImportRefusal> RefusedObjects);
}
