using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Previews;

/// <summary>Finds or makes the PDF preview of a document (ADR 0011).</summary>
internal sealed class DocumentPreviewer(
    IOptions<PreviewsOptions> options,
    PreviewCache cache,
    [FromKeyedServices(DocumentPreviewer.GateKey)] WorkGate gate,
    IDocumentConverter converter,
    IFreeSpaceReader freeSpace,
    IOptions<StorageOptions> storage,
    PreviewFailureRecord failures)
{
    public const string GateKey = "conversions";

    /// <summary>Extensions of the files that have a preview: PDF files, and office documents when LibreOffice is set.</summary>
    public IReadOnlyList<string> Extensions() => ConversionsEnabled
        ? [.. options.Value.PdfExtensions, .. options.Value.ConvertedExtensions]
        : options.Value.PdfExtensions;

    private bool ConversionsEnabled => !string.IsNullOrWhiteSpace(options.Value.LibreOfficePath);

    public async Task<PreviewResult> GetAsync(FileInfo source, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var extension = Path.GetExtension(source.Name);
        if (settings.PdfExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return await PdfSignature.MatchesAsync(source.FullName, cancellationToken).ConfigureAwait(false)
                ? PreviewResult.Ready(source.FullName)
                : PreviewResult.Unsupported;
        }

        if (!ConversionsEnabled || !settings.ConvertedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) || source.Length > settings.SourceMaximumBytes)
        {
            return PreviewResult.Unsupported;
        }

        var target = cache.PathOf(PreviewCache.Documents, source, "pdf", ".pdf");
        if (cache.TryTouch(target))
        {
            return PreviewResult.Ready(target);
        }

        using var slot = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        if (slot is null)
        {
            return PreviewResult.Busy;
        }

        // Another request may have converted it while this one waited for a slot.
        if (cache.TryTouch(target))
        {
            return PreviewResult.Ready(target);
        }

        if (!HasRoomFor(settings.OutputMaximumBytes))
        {
            failures.Record(PreviewFailureRecord.Document, "The disk of the data folder has too little free space left for a preview.");
            return PreviewResult.Failed;
        }

        if (!await converter.ConvertAsync(source, target, cancellationToken).ConfigureAwait(false))
        {
            return PreviewResult.Failed;
        }

        // Trimmed at once rather than at the next round: conversions of changed files would otherwise fill the disk that
        // also holds the users' files and the database.
        PreviewCache.Trim(cache.Folder(PreviewCache.Documents), settings.CacheMaximumBytes);
        return PreviewResult.Ready(target);
    }

    private bool HasRoomFor(long bytes)
    {
        var available = freeSpace.GetAvailableBytes(Directory.CreateDirectory(cache.Root).FullName);
        return available is null || available.Value - bytes >= storage.Value.MinimumFreeSpaceMegabytes * 1024L * 1024L;
    }
}
