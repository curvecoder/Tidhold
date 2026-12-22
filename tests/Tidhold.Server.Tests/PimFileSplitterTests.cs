using AwesomeAssertions;
using Tidhold.Server.Calendars;

namespace Tidhold.Server.Tests;

/// <summary>Cutting an imported <c>.vcf</c> or <c>.ics</c> file into the objects a collection stores.</summary>
public sealed class PimFileSplitterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SplitAsync_WhenAFileHoldsThreeCards_GivesEachCardWithItsFoldedLines()
    {
        using var reader = new StreamReader(FixturePath("google-contacts.vcf"));

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, maximumObjects: 100, Token);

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

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, maximumObjects: 100, Token);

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

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, maximumObjects: 2, Token);

        split.TooMany.Should().BeTrue();
    }

    [Fact]
    public async Task SplitAsync_WhenACardIsNotClosed_RefusesItAsNotValid()
    {
        using var reader = new StringReader("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Ana\r\nEND:VCARD\r\nBEGIN:VCARD\r\nVERSION:3.0\r\nFN:Bob\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, maximumObjects: 100, Token);

        split.Parts.Select(part => (part.Label, part.Refusal)).Should().Equal(("Ana", null), ("Bob", PimImportReasons.NotValid));
    }

    [Fact]
    public async Task SplitAsync_WhenTheFileHoldsAJournal_RefusesItAsUnsupported()
    {
        using var reader = new StringReader("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VJOURNAL\r\nUID:j1\r\nSUMMARY:Diary\r\nEND:VJOURNAL\r\nEND:VCALENDAR\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, maximumObjects: 100, Token);

        split.Parts.Select(part => (part.Label, part.Refusal)).Should().Equal(("Diary", PimImportReasons.UnsupportedComponent));
    }

    [Fact]
    public async Task SplitAsync_WhenAnEventHasNoUid_RefusesItAsNotValid()
    {
        using var reader = new StringReader("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nDTSTART:20261222T100000Z\r\nSUMMARY:Lost\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.Calendar, maximumObjects: 100, Token);

        split.Parts.Select(part => (part.Label, part.Refusal)).Should().Equal(("Lost", PimImportReasons.NotValid));
    }

    [Fact]
    public async Task SplitAsync_WhenCardsHaveNoUid_GivesEachOneAUidDerivedFromItsContent()
    {
        using var first = new StreamReader(FixturePath("google-contacts.vcf"));
        using var second = new StreamReader(FixturePath("google-contacts.vcf"));

        var once = await PimFileSplitter.SplitAsync(first, PimKind.AddressBook, maximumObjects: 100, Token);
        var twice = await PimFileSplitter.SplitAsync(second, PimKind.AddressBook, maximumObjects: 100, Token);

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

        var once = await PimFileSplitter.SplitAsync(first, PimKind.AddressBook, maximumObjects: 100, Token);
        var twice = await PimFileSplitter.SplitAsync(second, PimKind.AddressBook, maximumObjects: 100, Token);

        UidOf(twice.Parts.Single().Text).Should().Be(UidOf(once.Parts.Single().Text));
    }

    [Fact]
    public async Task SplitAsync_WhenTheFileHoldsTheSameCardWithoutUidTwice_KeepsItOnce()
    {
        const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Ana\r\nEND:VCARD\r\n";
        using var reader = new StringReader(card + card + "BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Bob\r\nEND:VCARD\r\n");

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, maximumObjects: 100, Token);

        split.Parts.Select(part => part.Label).Should().Equal("Ana", "Bob");
    }

    [Fact]
    public async Task SplitAsync_WhenACardHasItsOwnUid_KeepsItAsWritten()
    {
        const string card = "BEGIN:VCARD\r\nVERSION:3.0\r\nUID:urn:uuid:1\r\nFN:Ana\r\nEND:VCARD\r\n";
        using var reader = new StringReader(card);

        var split = await PimFileSplitter.SplitAsync(reader, PimKind.AddressBook, maximumObjects: 100, Token);

        split.Parts.Single().Text.Should().Be(card);
    }

    internal static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static string UidOf(string? text) =>
        (text ?? string.Empty).Split("\r\n").Where(line => line.StartsWith("UID:", StringComparison.Ordinal)).Select(line => line[4..]).Should().ContainSingle().Subject;

    private static int CountOf(string text, string line) => text.Split("\r\n").Count(entry => string.Equals(entry, line, StringComparison.Ordinal));
}
