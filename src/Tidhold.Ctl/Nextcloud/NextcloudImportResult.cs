using System.Globalization;

namespace Tidhold.Ctl.Nextcloud;

/// <summary>What one calendar or address book became in Tidhold, as the server reported it.</summary>
/// <param name="Kind"><c>calendar</c> or <c>address-book</c>.</param>
/// <param name="Name">Its name.</param>
/// <param name="Imported">Objects added.</param>
/// <param name="Updated">Objects changed.</param>
/// <param name="Unchanged">Objects already there.</param>
/// <param name="Refused">Objects Tidhold could not read.</param>
/// <param name="Note">Why the import stopped or did not happen, or empty.</param>
internal sealed record ImportedCollection(string Kind, string Name, int Imported, int Updated, int Unchanged, int Refused, string Note);

/// <summary>
/// What the server did with an import request, read from the file it writes next to the request (ADR 0052): whether it created
/// the account, where its home is, and what each calendar and address book became.
/// </summary>
internal sealed record NextcloudImportResult(bool AccountCreated, string Home, DateTimeOffset? LinkExpiresAt, IReadOnlyList<ImportedCollection> Collections, long? SpaceLeft = null)
{
    /// <summary>Added by the server to the path of the request.</summary>
    public const string Extension = ".result";

    /// <summary>The result, or null when a line is not one the server writes.</summary>
    public static NextcloudImportResult? Parse(IEnumerable<string> lines)
    {
        bool? created = null;
        string? home = null;
        DateTimeOffset? expiresAt = null;
        long? spaceLeft = null;
        var collections = new List<ImportedCollection>();
        foreach (var line in lines.Where(line => line.Length > 0))
        {
            var separator = line.IndexOf('=', StringComparison.Ordinal);
            var value = separator < 0 ? string.Empty : line[(separator + 1)..];
            switch (separator < 0 ? string.Empty : line[..separator])
            {
                case "account" when value is "created" or "existing":
                    created = string.Equals(value, "created", StringComparison.Ordinal);
                    break;
                case "home" when value.Length > 0:
                    home = value;
                    break;
                case "link-expires-at" when DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date):
                    expiresAt = date;
                    break;
                case "space-left" when long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes):
                    spaceLeft = bytes;
                    break;
                case "collection" when CollectionOf(value) is { } collection:
                    collections.Add(collection);
                    break;
                default:
                    return null;
            }
        }

        return created is { } accountCreated && home is not null ? new NextcloudImportResult(accountCreated, home, expiresAt, collections, spaceLeft) : null;
    }

    private static ImportedCollection? CollectionOf(string value)
    {
        var parts = value.Split('\t');
        if (parts.Length != 7)
        {
            return null;
        }

        var counts = parts[2..6].Select(part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : -1).ToArray();
        return counts.Any(count => count < 0) ? null : new ImportedCollection(parts[0], parts[1], counts[0], counts[1], counts[2], counts[3], parts[6]);
    }
}
