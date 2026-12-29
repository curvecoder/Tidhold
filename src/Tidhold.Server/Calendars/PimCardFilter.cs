using System.Xml.Linq;
using static Tidhold.Server.Calendars.PimXml;

namespace Tidhold.Server.Calendars;

/// <summary>A <c>text-match</c> of an address book query (RFC 6352 10.5.4).</summary>
internal sealed record PimTextMatch(string Text, string MatchType, bool Negate, StringComparison Comparison)
{
    public bool Matches(string value)
    {
        var found = MatchType switch
        {
            "equals" => value.Equals(Text, Comparison),
            "starts-with" => value.StartsWith(Text, Comparison),
            "ends-with" => value.EndsWith(Text, Comparison),
            _ => value.Contains(Text, Comparison),
        };
        return found != Negate;
    }
}

/// <summary>A <c>prop-filter</c>: a property that must be absent, or present with values that match its text matches.</summary>
internal sealed record PimPropertyFilter(string Name, bool MustBeAbsent, bool AllOf, IReadOnlyList<PimTextMatch> TextMatches)
{
    public bool Matches(IReadOnlyList<ContentLine> properties)
    {
        var values = properties.Where(property => IsNamed(property.Name)).Select(property => property.Value).ToList();
        if (MustBeAbsent || values.Count == 0)
        {
            return MustBeAbsent && values.Count == 0;
        }

        bool Holds(PimTextMatch match) => values.Exists(match.Matches);
        return TextMatches.Count == 0 || (AllOf ? TextMatches.All(Holds) : TextMatches.Any(Holds));
    }

    // A name without a group stands for the property in any group, such as "item1.EMAIL" (RFC 6352 10.5.1).
    private bool IsNamed(string property) =>
        string.Equals(property, Name, StringComparison.Ordinal)
        || (!Name.Contains('.', StringComparison.Ordinal) && property.EndsWith("." + Name, StringComparison.Ordinal));
}

/// <summary>
/// The filter of an address book query, applied to the properties of each card (RFC 6352 10.5). Parameter filters are not
/// applied, which can only answer more cards than asked, never fewer.
/// </summary>
internal sealed record PimCardFilter(bool AllOf, IReadOnlyList<PimPropertyFilter> Properties)
{
    /// <summary>
    /// Most conditions one query may hold. Each one reads every property of every card, and address books ask for a few: a name,
    /// an address, a number.
    /// </summary>
    private const int MostConditions = 100;

    /// <summary>Whether the filter holds more conditions than the server applies.</summary>
    public static bool IsTooLong(XElement? filter) =>
        filter is not null && filter.Elements(CardDav + "prop-filter").Sum(property => 1 + property.Elements(CardDav + "text-match").Count()) > MostConditions;

    /// <summary>The filter of the element, or one that keeps every card when the query has none.</summary>
    public static PimCardFilter Read(XElement? filter)
    {
        if (filter is null)
        {
            return new PimCardFilter(AllOf: false, []);
        }

        var properties = filter.Elements(CardDav + "prop-filter")
            .Select(property => new PimPropertyFilter(
                (property.Attribute("name")?.Value ?? string.Empty).ToUpperInvariant(),
                property.Element(CardDav + "is-not-defined") is not null,
                IsAllOf(property),
                [.. property.Elements(CardDav + "text-match").Select(ReadTextMatch)]))
            .ToList();
        return new PimCardFilter(IsAllOf(filter), properties);
    }

    public bool Matches(IReadOnlyList<ContentLine> card)
    {
        if (Properties.Count == 0)
        {
            return true;
        }

        return AllOf ? Properties.All(property => property.Matches(card)) : Properties.Any(property => property.Matches(card));
    }

    private static bool IsAllOf(XElement element) => string.Equals(element.Attribute("test")?.Value, "allof", StringComparison.Ordinal);

    // The default collation compares without case (RFC 6352 8.3). "i;octet" compares the exact characters.
    private static PimTextMatch ReadTextMatch(XElement match) =>
        new(
            match.Value,
            match.Attribute("match-type")?.Value ?? "contains",
            string.Equals(match.Attribute("negate-condition")?.Value, "yes", StringComparison.Ordinal),
            string.Equals(match.Attribute("collation")?.Value, "i;octet", StringComparison.Ordinal) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
