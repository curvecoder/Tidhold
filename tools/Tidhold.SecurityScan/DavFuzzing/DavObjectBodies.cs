using System.Globalization;
using System.Text;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// Calendar objects (RFC 5545) and contacts (RFC 6350) a <c>PUT</c> stores: valid first, then mutated the way a broken or
/// hostile client would write them.
/// </summary>
internal static class DavObjectBodies
{
    private const string Line = "\r\n";
    private const int MutationPercent = 50;

    public static byte[] Calendar(Random random, int budget)
    {
        var component = random.Pick(["VEVENT", "VTODO", "VJOURNAL"]);
        var text = new StringBuilder()
            .Append("BEGIN:VCALENDAR").Append(Line)
            .Append("VERSION:2.0").Append(Line)
            .Append("PRODID:-//davfuzz//EN").Append(Line)
            .Append("BEGIN:").Append(component).Append(Line)
            .Append("UID:").Append(random.MarkedName()).Append(Line)
            .Append("DTSTAMP:20240101T000000Z").Append(Line)
            .Append("DTSTART").Append(random.Pick([":20240101T090000Z", ";TZID=Europe/Paris:20240101T090000", ";VALUE=DATE:20240101", ":99991231T235959Z", ";TZID=Nowhere/Nothing:20240101T090000"])).Append(Line)
            .Append("DURATION:").Append(random.Pick(["PT1H", "P1D", "-PT1H", "P99999999W", "PT"])).Append(Line)
            .Append("SUMMARY:").Append(random.Word(1, 40)).Append(Line)
            .Append(random.Chance(30) ? "RRULE:" + random.Pick(["FREQ=DAILY;COUNT=10", "FREQ=SECONDLY", "FREQ=SECONDLY;COUNT=99999999", "FREQ=YEARLY;BYDAY=-53MO;BYMONTH=13", "FREQ=MINUTELY;UNTIL=99991231T000000Z"]) + Line : string.Empty)
            .Append("END:").Append(component).Append(Line)
            .Append("END:VCALENDAR").Append(Line);
        return Mutate(random, text.ToString(), "VCALENDAR", budget);
    }

    public static byte[] Contact(Random random, int budget)
    {
        var text = new StringBuilder()
            .Append("BEGIN:VCARD").Append(Line)
            .Append("VERSION:").Append(random.Pick(["3.0", "4.0", "2.1", "9.9"])).Append(Line)
            .Append("UID:").Append(random.MarkedName()).Append(Line)
            .Append("FN:").Append(random.Word(1, 40)).Append(Line)
            .Append("N:Doe;Jane;;;").Append(Line)
            .Append("EMAIL;TYPE=work:").Append(random.Word(1, 10)).Append("@example.invalid").Append(Line)
            .Append(random.Chance(20) ? "PHOTO;ENCODING=b;TYPE=JPEG:" + Convert.ToBase64String(random.Bytes(random.Next(1, 2048))) + Line : string.Empty)
            .Append("END:VCARD").Append(Line);
        return Mutate(random, text.ToString(), "VCARD", budget);
    }

    private static byte[] Mutate(Random random, string text, string outer, int budget)
    {
        if (!random.Chance(MutationPercent))
        {
            return Encoding.UTF8.GetBytes(text);
        }

        var mutated = random.Next(10) switch
        {
            0 => text.Replace("END:" + outer + Line, string.Empty, StringComparison.Ordinal),
            1 => Nest(random, text, outer, budget),
            2 => text.Replace(Line, "\n", StringComparison.Ordinal),
            3 => text.Replace("SUMMARY:", "SUMMARY:" + new string('s', random.Next(budget / 4, Math.Max(budget / 4 + 1, budget - text.Length - 64))), StringComparison.Ordinal)
                .Replace("FN:", "FN:" + new string('f', random.Next(1000, 4000)), StringComparison.Ordinal),
            4 => text.Replace(Line + "END:" + outer, Line + " folded" + Line + "\t" + Line + " " + Line + "END:" + outer, StringComparison.Ordinal),
            5 => text.Replace("UID:", "UID;X=\"a:b;c\";Y=\"" + random.Word(1, 10) + ":", StringComparison.Ordinal),
            6 => text + text,
            7 => text.Replace("BEGIN:" + outer + Line, "BEGIN:" + outer + Line + "BEGIN:VTIMEZONE" + Line + "TZID:" + random.Word(1, 10) + Line, StringComparison.Ordinal),
            8 => text[..random.Next(text.Length)],
            _ => text.Replace("UID:", "X-UID:", StringComparison.Ordinal),
        };
        var bytes = Encoding.UTF8.GetBytes(mutated);
        if (!random.Chance(20))
        {
            return bytes;
        }

        var at = random.Next(bytes.Length + 1);
        return [.. bytes[..at], .. random.Pick<byte[]>([[0x00], [0xFF, 0xFE], [0xC3, 0x28], [0xED, 0xA0, 0x80]]), .. bytes[at..]];
    }

    private static string Nest(Random random, string text, string outer, int budget)
    {
        var inner = random.Pick(["VALARM", "VEVENT", outer, "X-NESTED"]);
        var open = "BEGIN:" + inner + Line;
        var close = "END:" + inner + Line;
        var depth = random.Next(16, Math.Max(17, (budget - text.Length) / (open.Length + close.Length)));
        var nested = string.Concat(Enumerable.Repeat(open, depth)) + string.Concat(Enumerable.Repeat(close, depth));
        var at = text.IndexOf("END:", StringComparison.Ordinal);
        return at < 0 ? text + nested : text.Insert(at, nested);
    }

    /// <summary>A file of the home: text, bytes, or a calendar sent where files live.</summary>
    public static byte[] File(Random random, int maximumBytes) => random.Next(4) switch
    {
        0 => Encoding.UTF8.GetBytes("davfuzz " + random.Next().ToString(CultureInfo.InvariantCulture)),
        1 => random.Bytes(random.Next(0, maximumBytes + 1)),
        2 => Calendar(random, maximumBytes),
        _ => [],
    };
}
