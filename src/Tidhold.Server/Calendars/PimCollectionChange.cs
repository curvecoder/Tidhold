using System.Xml.Linq;

namespace Tidhold.Server.Calendars;

/// <summary>
/// The name and the color a PROPPATCH sets on a collection, and the properties refused because their value does not fit.
/// Null leaves the value as it is.
/// </summary>
internal sealed record PimCollectionChange(string? Name, string? Color, IReadOnlyList<XName> Refused)
{
    private static readonly XName DisplayName = PimXml.WebDav + "displayname";
    private static readonly XName CalendarColor = PimXml.AppleCalendar + "calendar-color";

    public static PimCollectionChange Read(IEnumerable<XElement> set, PimCollectionStore collections)
    {
        string? name = null;
        string? color = null;
        var refused = new List<XName>();
        foreach (var property in set)
        {
            var value = property.Value.Trim();
            if (property.Name == DisplayName)
            {
                name = value;
                AddWhen(!collections.IsValidName(value), property.Name, refused);
            }
            else if (property.Name == CalendarColor)
            {
                color = value;
                AddWhen(!IsColor(value), property.Name, refused);
            }
        }

        return new PimCollectionChange(name, color, refused);
    }

    /// <summary>Whether the text is a color as clients write it: <c>#RRGGBB</c> or <c>#RRGGBBAA</c>.</summary>
    public static bool IsColor(string value) =>
        value.Length is 7 or 9 && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit);

    private static void AddWhen(bool condition, XName name, List<XName> refused)
    {
        if (condition)
        {
            refused.Add(name);
        }
    }
}
