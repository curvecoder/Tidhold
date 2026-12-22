namespace Tidhold.Server.Calendars;

/// <summary>Reads the <c>UID</c> of a vCard (RFC 6350), and its property lines for <c>addressbook-query</c>.</summary>
internal static class VCardParser
{
    /// <summary>The CardDAV precondition of text that is not one vCard.</summary>
    public const string NotValid = "valid-address-data";

    private const string Card = "VCARD";

    /// <summary>
    /// The facts of a card. The <c>UID</c> is optional in vCard 3.0, so a card without one takes <paramref name="resourceName"/>,
    /// which is unique in its address book too.
    /// </summary>
    public static PimParseResult Parse(string text, string resourceName) =>
        Outline(text) is { } outline
            ? new PimParseResult(new PimObjectFacts(UidOf(outline.Outer) ?? resourceName, PimComponents.Card, null, null), null)
            : PimParseResult.Refused(NotValid);

    /// <summary>The property lines of the card, or none when the stored text no longer reads as one.</summary>
    public static IReadOnlyList<ContentLine> Properties(string text) => Outline(text)?.Outer.Properties ?? [];

    private static PimOutline? Outline(string text) =>
        ContentLineReader.Read(text) is { } lines ? PimComponentReader.Read(lines, Card) : null;

    private static string? UidOf(PimComponent card) => card.Find("UID")?.Value.Trim() is { Length: > 0 } uid ? uid : null;
}
