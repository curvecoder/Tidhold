namespace Tidhold.Server.Calendars;

/// <summary>
/// Reads the <c>UID</c> of a vCard 3.0 (RFC 2426) or 4.0 (RFC 6350), its version, and its property lines for
/// <c>addressbook-query</c>. Cards are stored as sent, in either version, and never converted from one to the other.
/// </summary>
internal static class VCardParser
{
    /// <summary>The CardDAV precondition of text that is not one vCard.</summary>
    public const string NotValid = "valid-address-data";

    /// <summary>The CardDAV precondition of a card in a version the server does not store, such as vCard 2.1.</summary>
    public const string NotSupported = "supported-address-data";

    /// <summary>The media type of the cards the server stores.</summary>
    public const string MediaType = "text/vcard";

    public const string Version3 = "3.0";

    public const string Version4 = "4.0";

    /// <summary>The versions of vCard the server stores, as the address book advertises them.</summary>
    public static readonly IReadOnlyList<string> Versions = [Version3, Version4];

    private const string Card = "VCARD";

    /// <summary>
    /// The facts of a card: exactly one <c>VERSION</c>, 3.0 or 4.0, and in 4.0 a formatted name, which RFC 6350 requires. The
    /// <c>UID</c> is optional in both versions, so a card without one takes <paramref name="resourceName"/>, which is unique
    /// in its address book too.
    /// </summary>
    public static PimParseResult Parse(string text, string resourceName)
    {
        if (Outline(text)?.Outer is not { } card || VersionOf(card) is not { } version)
        {
            return PimParseResult.Refused(NotValid);
        }

        if (!Versions.Contains(version, StringComparer.Ordinal))
        {
            return PimParseResult.Refused(NotSupported);
        }

        if (string.Equals(version, Version4, StringComparison.Ordinal) && card.Find("FN")?.Value.Trim() is not { Length: > 0 })
        {
            return PimParseResult.Refused(NotValid);
        }

        return new PimParseResult(new PimObjectFacts(UidOf(card) ?? resourceName, PimComponents.Card, null, null), null);
    }

    /// <summary>The version of a stored card, or null when its text no longer reads as one card with one version.</summary>
    public static string? VersionOf(string text) => Outline(text)?.Outer is { } card ? VersionOf(card) : null;

    /// <summary>The property lines of the card, or none when the stored text no longer reads as one.</summary>
    public static IReadOnlyList<ContentLine> Properties(string text) => Outline(text)?.Outer.Properties ?? [];

    private static PimOutline? Outline(string text) =>
        ContentLineReader.Read(text) is { } lines ? PimComponentReader.Read(lines, Card) : null;

    private static string? VersionOf(PimComponent card) =>
        card.Properties.Where(line => string.Equals(line.Name, "VERSION", StringComparison.Ordinal)).ToList() is [var version] ? version.Value.Trim() : null;

    private static string? UidOf(PimComponent card) => card.Find("UID")?.Value.Trim() is { Length: > 0 } uid ? uid : null;
}
