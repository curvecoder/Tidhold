using System.Runtime.CompilerServices;
using System.Text;

namespace Tidhold.Server.Calendars;

/// <summary>Why an object of an imported file was not stored, as the interface names it.</summary>
internal static class PimImportReasons
{
    /// <summary>The object breaks the rules a device's write would break too, such as a missing <c>UID</c> or end line.</summary>
    public const string NotValid = "not-valid";

    /// <summary>A journal, a free-busy entry or another component a calendar does not keep.</summary>
    public const string UnsupportedComponent = "unsupported-component";

    /// <summary>A card in a vCard version other than 3.0 and 4.0, such as 2.1.</summary>
    public const string UnsupportedVersion = "unsupported-version";

    /// <summary>An object larger than <see cref="CalendarOptions.MaximumObjectBytes"/>.</summary>
    public const string TooLarge = "too-large";

    /// <summary>A card whose <c>UID</c> an earlier card of the same file already has.</summary>
    public const string DuplicateUid = "duplicate-uid";
}

/// <summary>
/// One object cut from an imported file: its text, ready to be checked and stored, or the reason it was refused already.
/// </summary>
/// <param name="Position">Its rank in the file, from 1, which the report shows for an object without a name.</param>
/// <param name="Label">The name of the card or the summary of the event, empty when it has none.</param>
internal sealed record PimFilePart(int Position, string Label, string? Text, string? Refusal);

/// <summary>The objects of an imported file, or as many as the limit, with <see cref="TooMany"/> when it holds more.</summary>
internal sealed record PimFileSplit(IReadOnlyList<PimFilePart> Parts, bool TooMany);

/// <summary>One line of a file once unfolded, with the physical lines it was written on, which are stored as they were.</summary>
internal readonly record struct PimFileLine(ContentLine? Content, string Raw);

/// <summary>
/// Cuts an imported file into the objects a collection stores, reading it line by line: a <c>.vcf</c> into its cards, an
/// <c>.ics</c> into one calendar object per <c>UID</c> (<see cref="PimCalendarFileReader"/>).
/// </summary>
internal static class PimFileSplitter
{
    /// <summary>The end of a line in iCalendar and vCard text.</summary>
    public const string LineEnd = "\r\n";

    private const string Begin = "BEGIN";
    private const string End = "END";

    /// <summary>The objects of the file read by <paramref name="reader"/>, stopping as soon as it holds more than <paramref name="maximumObjects"/>.</summary>
    public static Task<PimFileSplit> SplitAsync(TextReader reader, PimKind kind, int maximumObjects, CancellationToken cancellationToken) =>
        kind == PimKind.AddressBook
            ? SplitCardsAsync(reader, maximumObjects, cancellationToken)
            : PimCalendarFileReader.SplitAsync(LinesAsync(reader, cancellationToken), maximumObjects);

    /// <summary>
    /// The unfolded lines of the file. A line that starts with a space or a tab continues the one before it (RFC 5545 3.1,
    /// RFC 6350 3.2), and empty lines are skipped.
    /// </summary>
    public static async IAsyncEnumerable<PimFileLine> LinesAsync(TextReader reader, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var raw = new StringBuilder();
        var logical = new StringBuilder();
        var first = true;
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            // Some editors start a UTF-8 file with a byte order mark, which is not part of the first line.
            var physical = first ? line.TrimStart('\uFEFF') : line;
            first = false;
            if (physical.Length > 0 && physical[0] is ' ' or '\t' && raw.Length > 0)
            {
                raw.Append(LineEnd).Append(physical);
                logical.Append(physical, 1, physical.Length - 1);
                continue;
            }

            if (raw.Length > 0)
            {
                yield return new PimFileLine(ContentLineReader.ReadLine(logical.ToString()), raw.ToString());
            }

            raw.Clear().Append(physical);
            logical.Clear().Append(physical);
        }

        if (raw.Length > 0)
        {
            yield return new PimFileLine(ContentLineReader.ReadLine(logical.ToString()), raw.ToString());
        }
    }

    /// <summary>Whether the line begins a component, the one named <paramref name="name"/> when it is given.</summary>
    public static bool IsBegin(PimFileLine line, string? name = null) => Is(line, Begin, name);

    /// <summary>Whether the line ends a component, the one named <paramref name="name"/> when it is given.</summary>
    public static bool IsEnd(PimFileLine line, string? name = null) => Is(line, End, name);

    /// <summary>
    /// The value of a text property as people read it, escaped commas, semicolons and new lines written plainly, cut at 100
    /// characters: enough to tell an object in the report.
    /// </summary>
    public static string LabelOf(string? value)
    {
        const int longest = 100;
        if (value is null)
        {
            return string.Empty;
        }

        var text = value.Trim()
            .Replace("\\n", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("\\,", ",", StringComparison.Ordinal)
            .Replace("\\;", ";", StringComparison.Ordinal)
            .Replace("\\\\", "\\", StringComparison.Ordinal);
        return text.Length <= longest ? text : text[..longest];
    }

    private static bool Is(PimFileLine line, string tag, string? name) =>
        line.Content is { } content
        && string.Equals(content.Name, tag, StringComparison.Ordinal)
        && (name is null || string.Equals(content.Value.Trim(), name, StringComparison.OrdinalIgnoreCase));

    private static async Task<PimFileSplit> SplitCardsAsync(TextReader reader, int maximumObjects, CancellationToken cancellationToken)
    {
        var parts = new List<PimFilePart>();
        var card = new StringBuilder();
        var depth = 0;
        string? name = null;
        string? uid = null;
        await foreach (var line in LinesAsync(reader, cancellationToken).ConfigureAwait(false))
        {
            if (depth == 0)
            {
                // Text between cards, which some exports write, belongs to no card and is skipped.
                if (!IsBegin(line, PimComponents.Card))
                {
                    continue;
                }

                if (parts.Count == maximumObjects)
                {
                    return new PimFileSplit(parts, TooMany: true);
                }

                card.Clear();
                (name, uid) = (null, null);
            }

            card.Append(line.Raw).Append(LineEnd);
            depth += IsBegin(line) ? 1 : 0;
            depth -= IsEnd(line) ? 1 : 0;
            if (depth == 1 && line.Content is { Name: "FN" or "UID" } content)
            {
                (name, uid) = string.Equals(content.Name, "FN", StringComparison.Ordinal) ? (content.Value, uid) : (name, content.Value);
            }

            if (depth == 0)
            {
                parts.Add(new PimFilePart(parts.Count + 1, LabelOf(name ?? uid), card.ToString(), null));
            }
        }

        if (depth > 0)
        {
            parts.Add(new PimFilePart(parts.Count + 1, LabelOf(name ?? uid), null, PimImportReasons.NotValid));
        }

        return new PimFileSplit(parts, TooMany: false);
    }
}
