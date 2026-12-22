using AwesomeAssertions;
using Tidhold.Server.Calendars;

namespace Tidhold.Server.Tests;

/// <summary>Reading the few fields the server keeps of an event, a task or a card (ADR 0045).</summary>
public sealed class PimObjectParserTests
{
    private static readonly DateTime Ten = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ParseCalendar_WhenAnEventHasUtcTimes_KeepsItsUidAndExactBounds()
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VEVENT", "UID:meeting-1", "DTSTART:20261222T100000Z", "DTEND:20261222T110000Z", "SUMMARY:Meeting", "END:VEVENT"));

        parsed.Refusal.Should().BeNull();
        parsed.Facts.Should().Be(new PimObjectFacts("meeting-1", PimComponents.Event, Ten.Ticks, Ten.AddHours(1).Ticks));
    }

    [Fact]
    public void ParseCalendar_WhenLinesAreFoldedWithCrLf_UnfoldsThem()
    {
        var text = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:long-\r\n uid\r\nDTSTART:20261222T100000Z\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";

        var parsed = CalendarObjectParser.Parse(text);

        parsed.Facts.Should().NotBeNull();
        parsed.Facts.Uid.Should().Be("long-uid");
    }

    [Fact]
    public void ParseCalendar_WhenTheTimeHasAZoneOrNone_WidensTheBoundsByFourteenHours()
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VEVENT", "UID:a", "DTSTART;TZID=Europe/Paris:20261222T100000", "DTEND;TZID=Europe/Paris:20261222T110000", "END:VEVENT"));

        parsed.Facts.Should().Be(new PimObjectFacts("a", PimComponents.Event, Ten.AddHours(-14).Ticks, Ten.AddHours(15).Ticks));
    }

    [Fact]
    public void ParseCalendar_WhenAnAllDayEventHasNoEnd_LastsOneDay()
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VEVENT", "UID:a", "DTSTART;VALUE=DATE:20261222", "END:VEVENT"));

        var midnight = new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc);
        parsed.Facts.Should().Be(new PimObjectFacts("a", PimComponents.Event, midnight.AddHours(-14).Ticks, midnight.AddDays(1).AddHours(14).Ticks));
    }

    [Theory]
    [InlineData("PT1H30M", 90)]
    [InlineData("P1D", 1440)]
    [InlineData("P1W", 10080)]
    [InlineData("P1DT2H", 1560)]
    public void ParseCalendar_WhenTheEventHasADuration_EndsAfterIt(string duration, int minutes)
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VEVENT", "UID:a", "DTSTART:20261222T100000Z", $"DURATION:{duration}", "END:VEVENT"));

        parsed.Facts.Should().NotBeNull();
        parsed.Facts.EndTicks.Should().Be(Ten.AddMinutes(minutes).Ticks);
    }

    [Theory]
    [InlineData("RRULE:FREQ=WEEKLY")]
    [InlineData("RDATE:20270101T100000Z")]
    public void ParseCalendar_WhenTheEventRepeats_HasNoEnd(string rule)
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VEVENT", "UID:a", "DTSTART:20261222T100000Z", "DTEND:20261222T110000Z", rule, "END:VEVENT"));

        parsed.Facts.Should().Be(new PimObjectFacts("a", PimComponents.Event, Ten.Ticks, null));
    }

    [Fact]
    public void ParseCalendar_WhenAnOverrideMovesAnOccurrenceEarlier_StartsAtTheEarliest()
    {
        var parsed = CalendarObjectParser.Parse(Calendar(
            "BEGIN:VEVENT", "UID:a", "DTSTART:20261222T100000Z", "RRULE:FREQ=DAILY", "END:VEVENT",
            "BEGIN:VEVENT", "UID:a", "RECURRENCE-ID:20261223T100000Z", "DTSTART:20261221T100000Z", "DTEND:20261221T110000Z", "END:VEVENT"));

        parsed.Facts.Should().Be(new PimObjectFacts("a", PimComponents.Event, Ten.AddDays(-1).Ticks, null));
    }

    [Fact]
    public void ParseCalendar_WhenATaskHasNoDates_MatchesEveryRange()
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VTODO", "UID:t", "SUMMARY:Buy bread", "END:VTODO"));

        parsed.Facts.Should().Be(new PimObjectFacts("t", PimComponents.Task, null, null));
    }

    [Fact]
    public void ParseCalendar_WhenATaskHasADueDate_EndsThen()
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VTODO", "UID:t", "DUE:20261222T100000Z", "END:VTODO"));

        parsed.Facts.Should().Be(new PimObjectFacts("t", PimComponents.Task, Ten.Ticks, Ten.Ticks));
    }

    [Fact]
    public void ParseCalendar_WhenAnAlarmAndATimeZoneAreInside_IgnoresTheirProperties()
    {
        var parsed = CalendarObjectParser.Parse(Calendar(
            "BEGIN:VTIMEZONE", "TZID:Europe/Paris", "BEGIN:STANDARD", "DTSTART:19701025T030000", "END:STANDARD", "END:VTIMEZONE",
            "BEGIN:VEVENT", "UID:a", "DTSTART:20261222T100000Z", "DTEND:20261222T110000Z",
            "BEGIN:VALARM", "TRIGGER:-PT15M", "DTSTART:19000101T000000Z", "END:VALARM", "END:VEVENT"));

        parsed.Facts.Should().Be(new PimObjectFacts("a", PimComponents.Event, Ten.Ticks, Ten.AddHours(1).Ticks));
    }

    [Fact]
    public void ParseCalendar_WhenAParameterValueHoldsAColon_ReadsTheValueAfterIt()
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VEVENT", "UID:a", "ORGANIZER;CN=\"Doe: John\":mailto:john@example.org", "DTSTART:20261222T100000Z", "END:VEVENT"));

        parsed.Facts.Should().NotBeNull();
        parsed.Facts.Uid.Should().Be("a");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a calendar")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nEND:VEVENT\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nEND:VTODO\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nDTSTART:20261222T100000Z\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:b\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nEND:VEVENT\r\nBEGIN:VTODO\r\nUID:a\r\nEND:VTODO\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nEND:VEVENT\r\nEND:VCALENDAR\r\nBEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\nNO-COLON-HERE\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n")]
    public void ParseCalendar_WhenTheTextIsNotOneCalendarObject_IsRefusedAsNotValid(string text)
    {
        var parsed = CalendarObjectParser.Parse(text);

        parsed.Facts.Should().BeNull();
        parsed.Refusal.Should().Be("valid-calendar-data");
    }

    [Fact]
    public void ParseCalendar_WhenComponentsNestTooDeep_IsRefusedAsNotValid()
    {
        var nested = string.Concat(Enumerable.Range(0, 50).Select(_ => "BEGIN:X-DEEP\r\n"));

        var parsed = CalendarObjectParser.Parse($"BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:a\r\n{nested}");

        parsed.Refusal.Should().Be("valid-calendar-data");
    }

    [Fact]
    public void ParseCalendar_WhenTheObjectIsAJournal_IsRefusedAsAnUnsupportedComponent()
    {
        var parsed = CalendarObjectParser.Parse(Calendar("BEGIN:VJOURNAL", "UID:j", "END:VJOURNAL"));

        parsed.Refusal.Should().Be("supported-calendar-component");
    }

    [Fact]
    public void ParseCard_WhenTheCardHasAUid_KeepsIt()
    {
        var parsed = VCardParser.Parse("BEGIN:VCARD\r\nVERSION:3.0\r\nUID:urn:uuid:4fbe8971\r\nFN:Ana Lopez\r\nEND:VCARD\r\n", "card.vcf");

        parsed.Facts.Should().Be(new PimObjectFacts("urn:uuid:4fbe8971", PimComponents.Card, null, null));
    }

    [Fact]
    public void ParseCard_WhenTheCardHasNoUid_TakesTheResourceName()
    {
        var parsed = VCardParser.Parse("BEGIN:VCARD\nVERSION:3.0\nFN:Ana\nEND:VCARD\n", "card.vcf");

        parsed.Facts.Should().NotBeNull();
        parsed.Facts.Uid.Should().Be("card.vcf");
    }

    [Theory]
    [InlineData("FN:Ana")]
    [InlineData("BEGIN:VCARD\r\nFN:Ana\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCARD\r\nFN:Ana\r\nEND:VCARD\r\nBEGIN:VCARD\r\nFN:Bob\r\nEND:VCARD\r\n")]
    [InlineData("BEGIN:VCARD\r\nFN:Ana\r\nEND:VCARD\r\n")]
    [InlineData("BEGIN:VCARD\r\nVERSION:3.0\r\nVERSION:4.0\r\nFN:Ana\r\nEND:VCARD\r\n")]
    public void ParseCard_WhenTheTextIsNotOneCard_IsRefusedAsNotValid(string text)
    {
        var parsed = VCardParser.Parse(text, "card.vcf");

        parsed.Facts.Should().BeNull();
        parsed.Refusal.Should().Be("valid-address-data");
    }

    [Fact]
    public void ParseCard_WhenTheCardIsVersion4WithFoldedLines_KeepsItsUid()
    {
        var parsed = VCardParser.Parse("BEGIN:VCARD\r\nVERSION:4.0\r\nUID:urn:uuid:\r\n 4fbe8971\r\nFN:Ana\r\n  Lopez\r\nEND:VCARD\r\n", "card.vcf");

        parsed.Refusal.Should().BeNull();
        parsed.Facts.Should().Be(new PimObjectFacts("urn:uuid:4fbe8971", PimComponents.Card, null, null));
    }

    [Fact]
    public void ParseCard_WhenAVersion4CardHasNoFormattedName_IsRefusedAsNotValid()
    {
        var parsed = VCardParser.Parse("BEGIN:VCARD\r\nVERSION:4.0\r\nUID:urn:uuid:4fbe8971\r\nN:Lopez;Ana;;;\r\nEND:VCARD\r\n", "card.vcf");

        parsed.Facts.Should().BeNull();
        parsed.Refusal.Should().Be("valid-address-data");
    }

    [Theory]
    [InlineData("VERSION:2.1")]
    [InlineData("VERSION:5.0")]
    public void ParseCard_WhenTheVersionIsNeither3Nor4_IsRefusedAsNotSupported(string version)
    {
        var parsed = VCardParser.Parse($"BEGIN:VCARD\r\n{version}\r\nFN:Ana\r\nEND:VCARD\r\n", "card.vcf");

        parsed.Facts.Should().BeNull();
        parsed.Refusal.Should().Be("supported-address-data");
    }

    [Theory]
    [InlineData("BEGIN:VCARD\r\nVERSION:4.0\r\nFN:Ana\r\nEND:VCARD\r\n", "4.0")]
    [InlineData("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Ana\r\nEND:VCARD\r\n", "3.0")]
    [InlineData("not a card", null)]
    public void VersionOf_WhenTheTextIsRead_GivesTheVersionOfTheCard(string text, string? expected)
    {
        VCardParser.VersionOf(text).Should().Be(expected);
    }

    private static string Calendar(params string[] lines) =>
        string.Join("\r\n", ["BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Tests//EN", .. lines, "END:VCALENDAR"]) + "\r\n";
}
