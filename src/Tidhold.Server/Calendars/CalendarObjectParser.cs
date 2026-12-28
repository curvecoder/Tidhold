namespace Tidhold.Server.Calendars;

/// <summary>
/// Reads the <c>UID</c>, the kind and the time bounds of an iCalendar object (RFC 4791 4.1): one <c>VCALENDAR</c> whose events
/// or tasks share one <c>UID</c>. Recurrences are not expanded: a repeating object has no end (ADR 0045).
/// </summary>
internal static class CalendarObjectParser
{
    /// <summary>The CalDAV precondition of text that is not one calendar object.</summary>
    public const string NotValid = "valid-calendar-data";

    /// <summary>The CalDAV precondition of a component the server does not keep, such as a journal.</summary>
    public const string UnsupportedComponent = "supported-calendar-component";

    private const string Calendar = "VCALENDAR";
    private static readonly string[] Unsupported = ["VJOURNAL", "VFREEBUSY"];
    private static readonly string[] TimeProperties = ["DTSTART", "DTEND", "DUE"];

    public static PimParseResult Parse(string text)
    {
        if (ContentLineReader.Read(text) is not { } lines || PimComponentReader.Read(lines, Calendar) is not { } outline)
        {
            return PimParseResult.Refused(NotValid);
        }

        if (outline.Inner.Exists(component => Unsupported.Contains(component.Name)))
        {
            return PimParseResult.Refused(UnsupportedComponent);
        }

        var main = outline.Inner.Where(component => component.Name is PimComponents.Event or PimComponents.Task).ToList();
        var uids = main.Select(component => component.Find("UID")?.Value.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (main.Select(component => component.Name).Distinct(StringComparer.Ordinal).Count() != 1 || uids is not [{ Length: > 0 } uid])
        {
            return PimParseResult.Refused(NotValid);
        }

        if (!main.TrueForAll(HasValidTimes))
        {
            return PimParseResult.Refused(NotValid);
        }

        var bounds = main.Select(BoundsOf).ToList();
        var start = bounds.Exists(bound => bound.Start is null) ? null : bounds.Min(bound => bound.Start);
        var end = bounds.Exists(bound => bound.End is null) ? null : bounds.Max(bound => bound.End);
        return new PimParseResult(new PimObjectFacts(uid, main[0].Name, start, end) { IsOccurrenceOnly = main.TrueForAll(component => component.Has("RECURRENCE-ID")) }, null);
    }

    private static (long? Start, long? End) BoundsOf(PimComponent component)
    {
        var start = TimeOf(component, "DTSTART");
        var due = TimeOf(component, "DUE");
        var isTask = string.Equals(component.Name, PimComponents.Task, StringComparison.Ordinal);
        if (isTask && start is null && due is null)
        {
            return (null, null);
        }

        var first = start ?? due;
        var last = isTask ? due ?? AfterDuration(component, start) : TimeOf(component, "DTEND") ?? AfterDuration(component, start) ?? DefaultEndOf(start);
        var repeats = component.Has("RRULE") || component.Has("RDATE");
        return (first is { } begin ? Earliest(begin) : null, repeats || last is not { } to ? null : Latest(to));
    }

    // A time that does not parse, or lies outside the range the server computes bounds in, makes the object invalid rather
    // than open-ended: RFC 4791 5.3.2.1 refuses such data with valid-calendar-data. A duration must also end in that range.
    private static bool HasValidTimes(PimComponent component)
    {
        if (Array.Exists(TimeProperties, name => component.Find(name) is { } line && CalendarTimeParser.Time(line) is null))
        {
            return false;
        }

        if (component.Find("DURATION") is not { } duration)
        {
            return true;
        }

        return CalendarTimeParser.Duration(duration.Value) is { } length
            && (TimeOf(component, "DTSTART") is not { } start || length <= CalendarTimeParser.Latest - start.Utc);
    }

    private static CalendarTime? TimeOf(PimComponent component, string name) =>
        component.Find(name) is { } line ? CalendarTimeParser.Time(line) : null;

    private static CalendarTime? AfterDuration(PimComponent component, CalendarTime? start) =>
        start is { } begin && component.Find("DURATION") is { } line && CalendarTimeParser.Duration(line.Value) is { } length
            ? begin with { Utc = begin.Utc + length }
            : null;

    // An event with a date and no end lasts the day. One with a time and no end takes no time (RFC 5545 3.6.1).
    private static CalendarTime? DefaultEndOf(CalendarTime? start) =>
        start is { IsDate: true } date ? date with { Utc = date.Utc.AddDays(1) } : start;

    private static long Earliest(CalendarTime time) => time.Exact ? time.Utc.Ticks : (time.Utc - CalendarTimeParser.LargestZoneOffset).Ticks;

    private static long Latest(CalendarTime time) => time.Exact ? time.Utc.Ticks : (time.Utc + CalendarTimeParser.LargestZoneOffset).Ticks;
}
