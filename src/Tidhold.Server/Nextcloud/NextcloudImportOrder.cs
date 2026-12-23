using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Tidhold.Server.Calendars;

namespace Tidhold.Server.Nextcloud;

/// <summary>A calendar or an address book exported from Nextcloud, as <c>tidholdctl import-nextcloud</c> carries it.</summary>
/// <param name="Kind">Calendar or address book.</param>
/// <param name="Name">Its name in Nextcloud, which the import gives to the collection it fills.</param>
/// <param name="Color">Its color in Nextcloud, or empty.</param>
/// <param name="Content">The <c>.ics</c> or <c>.vcf</c> export.</param>
internal sealed record NextcloudCollection(PimKind Kind, string Name, string Color, byte[] Content);

/// <summary>
/// What <c>tidholdctl import-nextcloud</c> asks, as it writes it: one <c>name=value</c> line per field, texts in base64url so
/// that no line break of a name or an export can add a field of its own (ADR 0052).
/// </summary>
/// <param name="UserName">The Tidhold account to fill, created when missing.</param>
/// <param name="DisplayName">The display name in Nextcloud, given to a new account.</param>
/// <param name="Email">The email address in Nextcloud, or empty, given to a new account for its notifications.</param>
/// <param name="ExpiresAt">When the invitation link of a new account stops working.</param>
/// <param name="TokenHash">SHA-256 of the token tidholdctl prints. The server never sees the token itself.</param>
/// <param name="Collections">The calendars and address books to import, in order.</param>
internal sealed record NextcloudImportOrder(
    string UserName,
    string DisplayName,
    string Email,
    DateTimeOffset ExpiresAt,
    byte[] TokenHash,
    IReadOnlyList<NextcloudCollection> Collections)
{
    private const int HashBytes = 32;

    private static readonly string[] SingleFields = ["user-name", "display-name", "email", "expires-at", "token-hash"];

    /// <summary>The order the lines hold, or the reason they hold none.</summary>
    public static (NextcloudImportOrder? Order, string? Error) Parse(IEnumerable<string> lines)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var collections = new List<NextcloudCollection>();
        foreach (var line in lines.Where(line => line.Length > 0))
        {
            var separator = line.IndexOf('=', StringComparison.Ordinal);
            var (key, value) = separator <= 0 ? (string.Empty, string.Empty) : (line[..separator], line[(separator + 1)..]);
            var error = key switch
            {
                "calendar" => AddCollection(collections, PimKind.Calendar, value),
                "address-book" => AddCollection(collections, PimKind.AddressBook, value),
                _ when SingleFields.Contains(key, StringComparer.Ordinal) && fields.TryAdd(key, value) => null,
                _ => "each line must be a known field, the single ones given once, such as user-name=ana.",
            };
            if (error is not null)
            {
                return (null, error);
            }
        }

        return Build(fields, collections);
    }

    private static (NextcloudImportOrder? Order, string? Error) Build(Dictionary<string, string> fields, List<NextcloudCollection> collections)
    {
        if (!fields.TryGetValue("user-name", out var userName) || string.IsNullOrWhiteSpace(userName))
        {
            return (null, "the user name is missing.");
        }

        if (Text(fields.GetValueOrDefault("display-name")) is not { } displayName || Text(fields.GetValueOrDefault("email", string.Empty)) is not { } email)
        {
            return (null, "display-name and email must be texts in base64url.");
        }

        if (!fields.TryGetValue("expires-at", out var expiry)
            || !DateTimeOffset.TryParse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
        {
            return (null, "expires-at must be a date and time.");
        }

        if (!fields.TryGetValue("token-hash", out var hash) || Bytes(hash) is not { Length: HashBytes } tokenHash)
        {
            return (null, "token-hash must be the SHA-256 of the token, in base64url.");
        }

        return (new NextcloudImportOrder(userName, displayName, email, expiresAt.ToUniversalTime(), tokenHash, collections), null);
    }

    // A calendar is name,color,content and an address book name,content, each part in base64url.
    private static string? AddCollection(List<NextcloudCollection> collections, PimKind kind, string value)
    {
        var parts = value.Split(',');
        var expected = kind == PimKind.Calendar ? 3 : 2;
        var name = parts.Length == expected ? Text(parts[0]) : null;
        var color = kind == PimKind.Calendar && parts.Length == expected ? Text(parts[1]) : string.Empty;
        var content = parts.Length == expected ? Bytes(parts[^1]) : null;
        if (name is null || color is null || content is null)
        {
            return $"each {(kind == PimKind.Calendar ? "calendar" : "address-book")} line must hold its parts in base64url, separated by commas.";
        }

        collections.Add(new NextcloudCollection(kind, name, color, content));
        return null;
    }

    private static byte[]? Bytes(string? text) => text is not null && Base64Url.IsValid(text) ? Base64Url.DecodeFromChars(text) : null;

    private static string? Text(string? text)
    {
        if (Bytes(text) is not { } bytes)
        {
            return null;
        }

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Broken UTF-8 is refused like broken base64: the request did not come from tidholdctl as it is.
            return null;
        }
    }
}
