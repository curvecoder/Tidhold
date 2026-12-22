using System.Text;

namespace Tidhold.Server.Calendars;

/// <summary>
/// Cuts an imported <c>.ics</c> file into calendar objects, one per <c>UID</c> (RFC 4791 4.1). A repeating event and the
/// occurrences it overrides share a <c>UID</c> and are kept together, wherever they stand in the file, with the
/// <c>VTIMEZONE</c> components their times name. The calendar's own properties are left out but for <c>VERSION</c>,
/// <c>PRODID</c> and <c>CALSCALE</c>: <c>METHOD</c> must not be stored (RFC 4791 4.1), and names such as
/// <c>X-WR-CALNAME</c> describe the exported calendar, not an event.
/// </summary>
internal sealed class PimCalendarFileReader
{
    private static readonly string[] KeptProperties = ["VERSION", "PRODID", "CALSCALE"];

    private readonly int _maximumObjects;
    private readonly Dictionary<string, string> _header = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _timeZones = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PimCalendarEntry> _byUid = new(StringComparer.Ordinal);
    private readonly List<PimCalendarEntry> _entries = [];
    private PimCalendarComponent? _current;
    private int _depth;

    private PimCalendarFileReader(int maximumObjects) => _maximumObjects = maximumObjects;

    public static async Task<PimFileSplit> SplitAsync(IAsyncEnumerable<PimFileLine> lines, int maximumObjects)
    {
        var reader = new PimCalendarFileReader(maximumObjects);
        await foreach (var line in lines.ConfigureAwait(false))
        {
            if (!reader.Accept(line))
            {
                return new PimFileSplit(reader.Parts(), TooMany: true);
            }
        }

        if (reader._current is { } unfinished)
        {
            reader._entries.Add(PimCalendarEntry.Refused(unfinished.Label, PimImportReasons.NotValid));
        }

        return new PimFileSplit(reader.Parts(), TooMany: false);
    }

    // False once the file holds more objects than the limit: the rest is not read.
    private bool Accept(PimFileLine line)
    {
        if (_current is { } current)
        {
            _depth += current.Add(line, _depth);
            if (_depth > 1)
            {
                return true;
            }

            _current = null;
            return Finish(current);
        }

        if (_depth == 0)
        {
            _depth = PimFileSplitter.IsBegin(line, "VCALENDAR") ? 1 : 0;
        }
        else if (PimFileSplitter.IsBegin(line) && line.Content is { } begin)
        {
            _current = new PimCalendarComponent(begin.Value.Trim().ToUpperInvariant());
            _depth += _current.Add(line, _depth);
        }
        else if (PimFileSplitter.IsEnd(line, "VCALENDAR"))
        {
            _depth = 0;
        }
        else if (line.Content is { } property && KeptProperties.Contains(property.Name, StringComparer.Ordinal))
        {
            _header.TryAdd(property.Name, line.Raw);
        }

        return true;
    }

    private bool Finish(PimCalendarComponent component)
    {
        if (string.Equals(component.Name, "VTIMEZONE", StringComparison.Ordinal))
        {
            if (component.TimeZoneId is { Length: > 0 } id)
            {
                _timeZones.TryAdd(id, component.Text);
            }

            return true;
        }

        if (component.Name is not PimComponents.Event and not PimComponents.Task)
        {
            return Add(PimCalendarEntry.Refused(component.Label, PimImportReasons.UnsupportedComponent));
        }

        if (component.Uid is not { Length: > 0 } uid)
        {
            return Add(PimCalendarEntry.Refused(component.Label, PimImportReasons.NotValid));
        }

        if (_byUid.TryGetValue(uid, out var entry))
        {
            entry.Components.Add(component);
            return true;
        }

        entry = new PimCalendarEntry(null, null, [component]);
        _byUid.Add(uid, entry);
        return Add(entry);
    }

    private bool Add(PimCalendarEntry entry)
    {
        if (_entries.Count == _maximumObjects)
        {
            return false;
        }

        _entries.Add(entry);
        return true;
    }

    private List<PimFilePart> Parts() => [.. _entries.Select((entry, index) => entry.Components.Count == 0
        ? new PimFilePart(index + 1, entry.Label ?? string.Empty, null, entry.Refusal)
        : new PimFilePart(index + 1, LabelOf(entry.Components), Assemble(entry.Components), null))];

    // The summary of the event itself, not of an occurrence it overrides, which some exports write first.
    private static string LabelOf(List<PimCalendarComponent> components) =>
        (components.Find(component => !component.OverridesOccurrence) ?? components[0]).Label;

    private string Assemble(List<PimCalendarComponent> components)
    {
        var text = new StringBuilder("BEGIN:VCALENDAR").Append(PimFileSplitter.LineEnd);
        text.Append(_header.GetValueOrDefault("VERSION") ?? "VERSION:2.0").Append(PimFileSplitter.LineEnd);
        text.Append(_header.GetValueOrDefault("PRODID") ?? "PRODID:-//Tidhold//Import//EN").Append(PimFileSplitter.LineEnd);
        if (_header.GetValueOrDefault("CALSCALE") is { } scale)
        {
            text.Append(scale).Append(PimFileSplitter.LineEnd);
        }

        var zones = components.SelectMany(component => component.TimeZonesUsed).Distinct(StringComparer.Ordinal);
        foreach (var zone in zones)
        {
            if (_timeZones.TryGetValue(zone, out var definition))
            {
                text.Append(definition);
            }
        }

        foreach (var component in components)
        {
            text.Append(component.Text);
        }

        return text.Append("END:VCALENDAR").Append(PimFileSplitter.LineEnd).ToString();
    }

    /// <summary>An object of the file: the components of one <c>UID</c>, or a component refused with its reason.</summary>
    private sealed record PimCalendarEntry(string? Label, string? Refusal, List<PimCalendarComponent> Components)
    {
        public static PimCalendarEntry Refused(string label, string reason) => new(label, reason, []);
    }

    /// <summary>One component of the calendar, such as an event with its alarms, and the few properties the split needs.</summary>
    private sealed class PimCalendarComponent(string name)
    {
        private readonly StringBuilder _text = new();
        private readonly HashSet<string> _timeZonesUsed = new(StringComparer.Ordinal);
        private string? _summary;

        public string Name { get; } = name;

        public string? Uid { get; private set; }

        public string? TimeZoneId { get; private set; }

        public bool OverridesOccurrence { get; private set; }

        public IEnumerable<string> TimeZonesUsed => _timeZonesUsed;

        public string Text => _text.ToString();

        public string Label => PimFileSplitter.LabelOf(_summary ?? Uid ?? Name);

        /// <summary>
        /// Adds a line read at <paramref name="depth"/>: 1 for its <c>BEGIN</c>, 2 for its own properties, more for an alarm's.
        /// Returns how the line changes the depth: 1 for a <c>BEGIN</c>, -1 for an <c>END</c>, 0 for a property.
        /// </summary>
        public int Add(PimFileLine line, int depth)
        {
            _text.Append(line.Raw).Append(PimFileSplitter.LineEnd);
            if (PimFileSplitter.IsBegin(line))
            {
                return 1;
            }

            if (PimFileSplitter.IsEnd(line))
            {
                return -1;
            }

            if (line.Content is not { } content)
            {
                return 0;
            }

            if (content.Parameter("TZID") is { Length: > 0 } zone)
            {
                _timeZonesUsed.Add(zone);
            }

            if (depth != 2)
            {
                return 0;
            }

            switch (content.Name)
            {
                case "UID":
                    Uid = content.Value.Trim();
                    break;
                case "SUMMARY":
                    _summary = content.Value;
                    break;
                case "TZID":
                    TimeZoneId = content.Value.Trim();
                    break;
                case "RECURRENCE-ID":
                    OverridesOccurrence = true;
                    break;
                default:
                    break;
            }

            return 0;
        }
    }
}
