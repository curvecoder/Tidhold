using System.Globalization;

namespace Tidhold.Server.Calendars;

/// <summary>A time read from iCalendar, and whether it is exact: only a time in UTC is, a local time or a date is not.</summary>
internal readonly record struct CalendarTime(DateTime Utc, bool Exact, bool IsDate);

/// <summary>Reads the dates, times and durations of iCalendar (RFC 5545 3.3.4, 3.3.5 and 3.3.6).</summary>
internal static class CalendarTimeParser
{
    /// <summary>
    /// The largest offset of a time zone from UTC. A time read without its zone is widened by it on both sides, so that a
    /// time-range query never misses the object whatever its zone (ADR 0045).
    /// </summary>
    public static readonly TimeSpan LargestZoneOffset = new(LargestZoneOffsetHours * TimeSpan.TicksPerHour);

    /// <summary>
    /// The earliest time an object may carry. With the widening by a zone offset on both sides, a day added to a date and a
    /// duration bounded by <see cref="Latest"/>, every bound the server computes stays inside the range of <see cref="DateTime"/>.
    /// </summary>
    public static readonly DateTime Earliest = new(2, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>The latest time an object may carry, a few days before the end of the range of <see cref="DateTime"/>.</summary>
    public static readonly DateTime Latest = new(9998, 12, 31, 23, 59, 59, DateTimeKind.Utc);

    private const int LargestZoneOffsetHours = 14;
    private const string DateFormat = "yyyyMMdd";
    private const string DateTimeFormat = "yyyyMMdd'T'HHmmss";
    private const int DaysPerWeek = 7;

    /// <summary>
    /// The time of a <c>DTSTART</c>, <c>DTEND</c> or <c>DUE</c> line, or null when it does not parse or falls outside
    /// <see cref="Earliest"/> and <see cref="Latest"/>.
    /// </summary>
    public static CalendarTime? Time(ContentLine line) => Parse(line) is { } time && time.Utc >= Earliest && time.Utc <= Latest ? time : null;

    private static CalendarTime? Parse(ContentLine line)
    {
        var value = line.Value.Trim();
        var isDate = string.Equals(line.Parameter("VALUE"), "DATE", StringComparison.OrdinalIgnoreCase) || value.Length == DateFormat.Length;
        if (isDate)
        {
            return DateTime.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
                ? new CalendarTime(DateTime.SpecifyKind(date, DateTimeKind.Utc), Exact: false, IsDate: true)
                : null;
        }

        var exact = value.EndsWith('Z') && line.Parameter("TZID") is null;
        var local = value.TrimEnd('Z');
        return DateTime.TryParseExact(local, DateTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time)
            ? new CalendarTime(DateTime.SpecifyKind(time, DateTimeKind.Utc), exact, IsDate: false)
            : null;
    }

    /// <summary>
    /// A <c>DURATION</c> such as <c>PT1H30M</c>, <c>P1D</c>, <c>P2W</c> or <c>PT0S</c>, or null when it does not parse or is
    /// longer than the range from <see cref="Earliest"/> to <see cref="Latest"/>.
    /// </summary>
    public static TimeSpan? Duration(string text)
    {
        var value = text.Trim().TrimStart('+');
        if (value.Length < 3 || value[0] != 'P')
        {
            return null;
        }

        var total = TimeSpan.Zero;
        var inTime = false;
        var number = 0L;
        var digits = 0;
        for (var index = 1; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsAsciiDigit(character) && digits < 9)
            {
                number = (number * 10) + (character - '0');
                digits++;
                continue;
            }

            if (character == 'T' && !inTime && digits == 0)
            {
                inTime = true;
                continue;
            }

            if (digits == 0 || UnitOf(character, inTime) is not { } unit || number > (Latest - Earliest - total).Ticks / unit.Ticks)
            {
                return null;
            }

            total += unit * number;
            number = 0;
            digits = 0;
        }

        return digits == 0 ? total : null;
    }

    private static TimeSpan? UnitOf(char unit, bool inTime) => (unit, inTime) switch
    {
        ('W', false) => new TimeSpan(DaysPerWeek * TimeSpan.TicksPerDay),
        ('D', false) => new TimeSpan(TimeSpan.TicksPerDay),
        ('H', true) => new TimeSpan(TimeSpan.TicksPerHour),
        ('M', true) => new TimeSpan(TimeSpan.TicksPerMinute),
        ('S', true) => new TimeSpan(TimeSpan.TicksPerSecond),
        _ => null,
    };
}
