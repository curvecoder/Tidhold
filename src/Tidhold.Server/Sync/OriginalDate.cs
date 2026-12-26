using System.Globalization;

namespace Tidhold.Server.Sync;

/// <summary>
/// The date a file had on the computer that sends it. It is kept beside the file and never set on it: the entity tag is made
/// of the date the server wrote the file, and two contents must not share it (ADR 0059).
/// </summary>
internal static class OriginalDate
{
    /// <summary>Header of an upload, a date and time in ISO 8601 with its offset.</summary>
    public const string HeaderName = "Tidhold-Modified-At";

    /// <summary>Reads the header. A missing one gives no date, and one that cannot be read refuses the upload.</summary>
    public static bool TryRead(HttpRequest request, out DateTimeOffset? date)
    {
        date = null;
        var text = request.Headers[HeaderName].ToString();
        if (text.Length == 0)
        {
            return true;
        }

        if (!DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var read))
        {
            return false;
        }

        date = read.ToUniversalTime();
        return true;
    }

    public static IResult Refusal() =>
        TypedResults.Problem("The Tidhold-Modified-At header must be a date in ISO 8601.", statusCode: StatusCodes.Status400BadRequest, title: "The date of the file cannot be read.");
}
