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

    /// <summary>Changed dates of an event the calendar holds, which would take the place of the whole event.</summary>
    public const string OccurrenceOnly = "occurrence-only";
}

/// <summary>
/// One object cut from an imported file: its text, ready to be checked and stored, or the reason it was refused already.
/// </summary>
/// <param name="Position">Its rank in the file, from 1, which the report shows for an object without a name.</param>
/// <param name="Label">The name of the card or the summary of the event, empty when it has none.</param>
internal sealed record PimFilePart(int Position, string Label, string? Text, string? Refusal);

/// <summary>
/// The objects of an imported file. <see cref="TooMany"/> says that it holds more than the limit, and <see cref="TooLong"/>
/// that their text would take more than the limit once cut apart.
/// </summary>
internal sealed record PimFileSplit(IReadOnlyList<PimFilePart> Parts, bool TooMany, bool TooLong = false);

/// <summary>What bounds the work and the memory of cutting one file.</summary>
/// <param name="MaximumObjects">Most objects the file may hold.</param>
/// <param name="MaximumObjectBytes">Longest object kept. A longer one is refused before its text is built.</param>
/// <param name="MaximumTextBytes">Longest text all the objects may take together, with the time zones copied into each.</param>
internal sealed record PimSplitLimits(int MaximumObjects, int MaximumObjectBytes, int MaximumTextBytes);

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

    /// <summary>The objects of the file read by <paramref name="reader"/>, stopping as soon as it holds more than the limit.</summary>
    public static Task<PimFileSplit> SplitAsync(TextReader reader, PimKind kind, PimSplitLimits limits, CancellationToken cancellationToken) =>
        kind == PimKind.AddressBook
            ? SplitCardsAsync(reader, limits.MaximumObjects, cancellationToken)
            : PimCalendarFileReader.SplitAsync(LinesAsync(reader, cancellationToken), limits);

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

    // A card without a UID receives one derived from its content, written into its text, so that importing the same file
    // again finds the cards it added (ADR 0049). The same card twice in a file is kept once: it is one contact.
    private static async Task<PimFileSplit> SplitCardsAsync(TextReader reader, int maximumObjects, CancellationToken cancellationToken)
    {
        var parts = new List<PimFilePart>();
        var derivedUids = new HashSet<string>(StringComparer.Ordinal);
        using var card = new PimFileCard();
        var (depth, position) = (0, 0);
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

                card.Start(++position);
            }

            depth += IsBegin(line) ? 1 : 0;
            depth -= IsEnd(line) ? 1 : 0;
            card.Add(line, depth);
            if (depth > 0)
            {
                continue;
            }

            var (text, derivedUid) = card.Finish();
            if (derivedUid is null || derivedUids.Add(derivedUid))
            {
                parts.Add(new PimFilePart(card.Position, card.Label, text, null));
            }
        }

        if (depth > 0)
        {
            parts.Add(new PimFilePart(card.Position, card.Label, null, PimImportReasons.NotValid));
        }

        return new PimFileSplit(parts, TooMany: false);
    }

    /// <summary>The card being read: its physical lines as written, its name and its <c>UID</c>.</summary>
    private sealed class PimFileCard : IDisposable
    {
        private readonly StringBuilder _text = new();
        private readonly PimDerivedUid _derived = new();
        private int _lastLineStart;
        private string? _name;
        private string? _uid;

        /// <summary>Its rank among the cards of the file, from 1.</summary>
        public int Position { get; private set; }

        public string Label => LabelOf(_name ?? _uid);

        public void Start(int position)
        {
            _text.Clear();
            (_name, _uid, Position) = (null, null, position);
            _derived.Take();
        }

        /// <summary>Adds a line, with the depth it leaves: 1 for the card's own properties, 0 once the card is closed.</summary>
        public void Add(PimFileLine line, int depth)
        {
            _lastLineStart = _text.Length;
            _text.Append(line.Raw).Append(LineEnd);
            _derived.Add(line);
            if (depth == 1 && line.Content is { Name: "FN" or "UID" } content)
            {
                (_name, _uid) = string.Equals(content.Name, "FN", StringComparison.Ordinal) ? (content.Value, _uid) : (_name, content.Value);
            }
        }

        /// <summary>
        /// The text to store and, for a card without a <c>UID</c>, the one derived from its content, written just before its
        /// last line: vCard 4.0 wants <c>VERSION</c> right after <c>BEGIN</c>, and the end line closes every version.
        /// </summary>
        public (string Text, string? DerivedUid) Finish()
        {
            var derived = _derived.Take();
            if (!string.IsNullOrWhiteSpace(_uid))
            {
                return (_text.ToString(), null);
            }

            return (_text.Insert(_lastLineStart, $"UID:{derived}{LineEnd}").ToString(), derived);
        }

        public void Dispose() => _derived.Dispose();
    }
}
