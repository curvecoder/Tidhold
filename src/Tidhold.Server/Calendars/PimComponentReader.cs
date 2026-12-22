namespace Tidhold.Server.Calendars;

/// <summary>A component of an object, such as a <c>VEVENT</c>, with its own property lines, not those of the components inside it.</summary>
internal sealed record PimComponent(string Name, List<ContentLine> Properties)
{
    public ContentLine? Find(string name)
    {
        var index = Properties.FindIndex(line => string.Equals(line.Name, name, StringComparison.Ordinal));
        return index < 0 ? null : Properties[index];
    }

    public bool Has(string name) => Properties.Exists(line => string.Equals(line.Name, name, StringComparison.Ordinal));
}

/// <summary>The outer component of an object, with its own lines and the components right below it.</summary>
internal sealed record PimOutline(PimComponent Outer, List<PimComponent> Inner);

/// <summary>
/// Follows the <c>BEGIN</c> and <c>END</c> lines of an object. The nesting is bounded: real objects go three levels deep (a
/// calendar, an event, an alarm), and a deeper text is refused rather than followed.
/// </summary>
internal sealed class PimComponentReader
{
    private const int MaximumNesting = 8;

    private readonly Stack<string> _open = new();
    private readonly PimOutline _outline;
    private bool _closed;

    private PimComponentReader(string outer) => _outline = new PimOutline(new PimComponent(outer, []), []);

    /// <summary>The outline of the text, or null when it is not exactly one well-nested <paramref name="outer"/> component.</summary>
    public static PimOutline? Read(IEnumerable<ContentLine> lines, string outer)
    {
        var reader = new PimComponentReader(outer);
        return lines.All(reader.Accept) && reader._closed ? reader._outline : null;
    }

    private bool Accept(ContentLine line) => !_closed && line.Name switch
    {
        "BEGIN" => Begin(line.Value.Trim().ToUpperInvariant()),
        "END" => End(line.Value.Trim().ToUpperInvariant()),
        _ => Property(line),
    };

    private bool Begin(string name)
    {
        if ((_open.Count == 0 && !string.Equals(name, _outline.Outer.Name, StringComparison.Ordinal)) || _open.Count >= MaximumNesting)
        {
            return false;
        }

        if (_open.Count == 1)
        {
            _outline.Inner.Add(new PimComponent(name, []));
        }

        _open.Push(name);
        return true;
    }

    private bool End(string name)
    {
        if (_open.Count == 0 || !string.Equals(_open.Pop(), name, StringComparison.Ordinal))
        {
            return false;
        }

        _closed = _open.Count == 0;
        return true;
    }

    private bool Property(ContentLine line)
    {
        switch (_open.Count)
        {
            case 0:
                return false;
            case 1:
                _outline.Outer.Properties.Add(line);
                break;
            case 2:
                _outline.Inner[^1].Properties.Add(line);
                break;
            default:
                // A property of a component deeper down, such as the trigger of an alarm, which the server does not read.
                break;
        }

        return true;
    }
}
