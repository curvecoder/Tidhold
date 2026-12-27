using AwesomeAssertions;
using Tidhold.Server.Calendars;

namespace Tidhold.Server.Tests;

/// <summary>Cutting an imported <c>.vcf</c> or <c>.ics</c> file into the objects a collection stores.</summary>
public sealed class PimFileSplitterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static PimSplitLimits Limits(int objects, int objectBytes = 262144, int textBytes = 33554432) => new(objects, objectBytes, textBytes);

    [Fact]
    public async Task SplitAsync_WhenManyEventsShareALongTimeZone_RefusesEachWithoutBuildingItsText()
    {
        using var reader = new StringReader(CalendarOf(events: 2000, timeZoneBytes: 300_000));
        var before = GC.GetAllocatedBytesForCurrentThread();

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, Limits(10000), Token);

        split.Parts.Should().HaveCount(2000).And.OnlyContain(part => part.Text == null && part.Refusal == PimImportReasons.TooLarge);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100_000_000, "a copy of the time zone per event would take over a gigabyte");
    }

    [Fact]
    public async Task SplitAsync_WhenTheEventsTogetherPassTheTextLimit_SaysTheyAreTooLong()
    {
        using var reader = new StringReader(CalendarOf(events: 100, timeZoneBytes: 10_000));

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, Limits(10000, textBytes: 500_000), Token);

        split.TooLong.Should().BeTrue();
        split.Parts.Should().BeEmpty();
    }

    [Fact]
    public async Task SplitAsync_WhenAnEventHoldsAccents_CountsItsBytesAsStored()
    {
        const string file = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\nBEGIN:VEVENT\r\nUID:a\r\nSUMMARY:Fête d'été\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var bytes = System.Text.Encoding.UTF8.GetByteCount(file);
        using var fits = new StringReader(file);
        using var tooLong = new StringReader(file);

        var kept = await PimFileSplitter.SplitAsync(fits, PimKind.Calendar, Limits(10, bytes), Token);
        var refused = await PimFileSplitter.SplitAsync(tooLong, PimKind.Calendar, Limits(10, bytes - 1), Token);

        kept.Parts.Should().ContainSingle().Which.Text.Should().Be(file);
        refused.Parts.Should().ContainSingle().Which.Refusal.Should().Be(PimImportReasons.TooLarge);
    }

    private static string CalendarOf(int events, int timeZoneBytes)
    {
        var text = new System.Text.StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VTIMEZONE\r\nTZID:Long\r\n");
        for (var length = 0; length < timeZoneBytes; length += 72)
        {
            text.Append("COMMENT:").Append('x', 62).Append("\r\n");
        }

        text.Append("END:VTIMEZONE\r\n");
        for (var index = 0; index < events; index++)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"BEGIN:VEVENT\r\nUID:{index}\r\nDTSTART;TZID=Long:20270101T100000\r\nEND:VEVENT\r\n");
        }

        return text.Append("END:VCALENDAR\r\n").ToString();
    }

    [Fact]
    public async Task SplitAsync_WhenAFileHoldsThreeCards_GivesEachCardWithItsFoldedLines()
    {
        using var reader = new StreamReader(FixturePath("google-contacts.vcf"));

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, Limits(100), Token);

        split.TooMany.Should().BeFalse();
        split.Parts.Select(part => part.Label).Should().Equal("Jeanne Martin", "Paul Durand", "Cabinet médical");
        split.Parts.Should().OnlyContain(part => part.Refusal == null);
        split.Parts[0].Text.Should().StartWith("BEGIN:VCARD\r\nVERSION:3.0\r\n").And.EndWith("END:VCARD\r\n")
            .And.Contain("PHOTO:https://photos.example.com/contacts/AKfycbz0123456789abcdefghijklmnopqrstuvw\r\n xyzABCDEFGHIJKLMNOPQRSTUVWXYZ");
    }

    [Fact]
    public async Task SplitAsync_WhenEventsShareAUid_GroupsThemWithTheTimeZonesTheyUse()
    {
        using var reader = new StreamReader(FixturePath("google-calendar.ics"));

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, Limits(100), Token);

        split.Parts.Select(part => part.Label).Should().Equal("Judo", "Noël");
        var judo = split.Parts[0].Text ?? string.Empty;
        CountOf(judo, "BEGIN:VEVENT").Should().Be(2);
        CountOf(judo, "BEGIN:VTIMEZONE").Should().Be(1);
        judo.Should().StartWith("BEGIN:VCALENDAR\r\n").And.EndWith("END:VCALENDAR\r\n").And.Contain("PRODID:-//Google Inc//Google Calendar 70.9054//EN");
        judo.Should().NotContain("METHOD:").And.NotContain("X-WR-CALNAME");
        (split.Parts[1].Text ?? string.Empty).Should().NotContain("VTIMEZONE").And.Contain("BEGIN:VALARM");
    }

    [Fact]
    public async Task SplitAsync_WhenTheFileHoldsMoreObjectsThanTheLimit_SaysItHoldsTooMany()
    {
        using var reader = new StreamReader(FixturePath("google-contacts.vcf"));

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, Limits(2), Token);

        split.TooMany.Should().BeTrue();
    }

    [Fact]
    public async Task SplitAsync_WhenACardIsNotClosed_RefusesItAsNotValid()
    {
        using var reader = new StringReader("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Ana\r\nEND:VCARD\r\nBEGIN:VCARD\r\nVERSION:3.0\r\nFN:Bob\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, Limits(100), Token);

        split.Parts.Select(part => (part.Label, part.Refusal)).Should().Equal(("Ana", null), ("Bob", PimImportReasons.NotValid));
    }

    [Fact]
    public async Task SplitAsync_WhenTheFileHoldsAJournal_RefusesItAsUnsupported()
    {
        using var reader = new StringReader("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VJOURNAL\r\nUID:j1\r\nSUMMARY:Diary\r\nEND:VJOURNAL\r\nEND:VCALENDAR\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, Limits(100), Token);

        split.Parts.Select(part => (part.Label, part.Refusal)).Should().Equal(("Diary", PimImportReasons.UnsupportedComponent));
    }

    [Fact]
    public async Task SplitAsync_WhenAnEventHasNoUid_RefusesItAsNotValid()
    {
        using var reader = new StringReader("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nDTSTART:20261222T100000Z\r\nSUMMARY:Lost\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, Limits(100), Token);

        split.Parts.Select(part => (part.Label, part.Refusal)).Should().Equal(("Lost", PimImportReasons.NotValid));
    }

    [Fact]
    public async Task SplitAsync_WhenCardsHaveNoUid_GivesEachOneAUidDerivedFromItsContent()
    {
        using var first = new StreamReader(FixturePath("google-contacts.vcf"));
        using var second = new StreamReader(FixturePath("google-contacts.vcf"));

        var once = await PimFileSplitter.SplitAsync(first, PimKind.AddressBook, Limits(100), Token);
        var twice = await PimFileSplitter.SplitAsync(second, PimKind.AddressBook, Limits(100), Token);

        var uids = once.Parts.Select(part => UidOf(part.Text)).ToList();
        uids.Should().OnlyContain(uid => uid.StartsWith(PimDerivedUid.Prefix, StringComparison.Ordinal));
        uids.Should().OnlyHaveUniqueItems();
        twice.Parts.Select(part => UidOf(part.Text)).Should().Equal(uids);
        once.Parts.Select(part => part.Label).Should().Equal("Jeanne Martin", "Paul Durand", "Cabinet médical");
    }

    [Fact]
    public async Task SplitAsync_WhenACardWithoutUidDiffersOnlyByItsRevision_GivesItTheSameUid()
    {
        const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nPRODID:{0}\r\nFN:Ana\r\nREV:{1}\r\nEND:VCARD\r\n";
        using var first = new StringReader(string.Format(System.Globalization.CultureInfo.InvariantCulture, card, "-//One//EN", "20260101T000000Z"));
        using var second = new StringReader(string.Format(System.Globalization.CultureInfo.InvariantCulture, card, "-//Two//EN", "20261222T000000Z"));

        var once = await PimFileSplitter.SplitAsync(first, PimKind.AddressBook, Limits(100), Token);
        var twice = await PimFileSplitter.SplitAsync(second, PimKind.AddressBook, Limits(100), Token);

        UidOf(twice.Parts.Single().Text).Should().Be(UidOf(once.Parts.Single().Text));
    }

    [Fact]
    public async Task SplitAsync_WhenTheFileHoldsTheSameCardWithoutUidTwice_KeepsItOnce()
    {
        const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Ana\r\nEND:VCARD\r\n";
        using var reader = new StringReader(card + card + "BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Bob\r\nEND:VCARD\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, Limits(100), Token);

        split.Parts.Select(part => part.Label).Should().Equal("Ana", "Bob");
    }

    [Fact]
    public async Task SplitAsync_WhenACardHasItsOwnUid_KeepsItAsWritten()
    {
        const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nUID:urn:uuid:1\r\nFN:Ana\r\nEND:VCARD\r\n";
        using var reader = new StringReader(card);

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, Limits(100), Token);

        split.Parts.Single().Text.Should().Be(card);
    }

    internal static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static string UidOf(string? text) =>
        (text ?? string.Empty).Split("\r\n").Where(line => line.StartsWith("UID:", StringComparison.Ordinal)).Select(line => line[4..]).Should().ContainSingle().Subject;

    private static int CountOf(string text, string line) => text.Split("\r\n").Count(entry => string.Equals(entry, line, StringComparison.Ordinal));
}
