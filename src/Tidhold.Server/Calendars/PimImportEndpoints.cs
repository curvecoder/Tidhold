using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>
/// The import of an <c>.ics</c> or a <c>.vcf</c> file into a calendar or an address book, from the interface. The body is
/// the file itself.
/// </summary>
internal static class PimImportEndpoints
{
    public static async Task<IResult> ImportAsync(HttpContext context, Guid id, UserManager<TidholdUser> users, PimImporter importer, IOptions<CalendarOptions> options)
    {
        if (ShareEndpoints.CallerOf(context, users) is not { } userId)
        {
            return TypedResults.Unauthorized();
        }

        var request = context.Request;
        var result = await importer.ImportAsync(userId, id, request.Body, request.ContentLength, context.RequestAborted).ConfigureAwait(false);
        if (result.Report is { } report)
        {
            return TypedResults.Ok(report);
        }

        var limits = options.Value;
        return result.Refusal switch
        {
            PimImportRefusal.ReadOnly => Problem(StatusCodes.Status403Forbidden, "You can only view this calendar or address book."),
            PimImportRefusal.FileTooLarge => Problem(StatusCodes.Status413PayloadTooLarge, $"An imported file cannot be larger than {limits.MaximumImportBytes} bytes."),
            PimImportRefusal.TooManyObjects => Problem(
                StatusCodes.Status413PayloadTooLarge,
                $"An imported file cannot hold more than {limits.MaximumImportObjects} events, tasks or cards. Split it into smaller files."),
            PimImportRefusal.TextTooLong => Problem(
                StatusCodes.Status413PayloadTooLarge,
                $"Once cut into events, an imported file cannot take more than {limits.MaximumImportTextBytes} bytes. Split it into smaller files."),
            PimImportRefusal.NotUtf8 => Problem(StatusCodes.Status400BadRequest, "The file is not UTF-8 text. Export it again, or save it as UTF-8 in a text editor."),
            PimImportRefusal.Empty when result.Kind == PimKind.Calendar =>
                Problem(StatusCodes.Status400BadRequest, "The file holds no event or task. Choose a calendar file, whose name ends in .ics."),
            PimImportRefusal.Empty => Problem(StatusCodes.Status400BadRequest, "The file holds no contact card. Choose a contacts file, whose name ends in .vcf."),
            _ => TypedResults.NotFound(),
        };
    }

    private static IResult Problem(int statusCode, string title) => TypedResults.Problem(statusCode: statusCode, title: title);

    /// <summary>
    /// The largest body an import accepts: the setting, plus the one byte past it that tells the import the file is longer,
    /// so that it answers with its own message rather than the server cutting the request. Read per request, so a change
    /// of the setting applies at once.
    /// </summary>
    internal sealed class PimImportBodyLimit(IServiceProvider services) : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => services.GetRequiredService<IOptions<CalendarOptions>>().Value.MaximumImportBytes + 1L;
    }
}
