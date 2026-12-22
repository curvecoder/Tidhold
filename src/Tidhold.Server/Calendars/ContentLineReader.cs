using System.Text;

namespace Tidhold.Server.Calendars;

/// <summary>One property line of iCalendar or vCard: <c>NAME;PARAMETERS:VALUE</c> (RFC 5545 3.1, RFC 6350 3.3).</summary>
/// <param name="Name">The property name in upper case.</param>
/// <param name="Parameters">The parameters as written, without the first semicolon, or empty.</param>
/// <param name="Value">Everything after the first colon outside quotes.</param>
internal readonly record struct ContentLine(string Name, string Parameters, string Value)
{
    /// <summary>The value of the parameter <paramref name="name"/>, unquoted, or null when the line has none.</summary>
    public string? Parameter(string name)
    {
        foreach (var parameter in SplitOutsideQuotes(Parameters, ';'))
        {
            var equals = parameter.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0 && string.Equals(parameter[..equals], name, StringComparison.OrdinalIgnoreCase))
            {
                return parameter[(equals + 1)..].Trim('"');
            }
        }

        return null;
    }

    private static IEnumerable<string> SplitOutsideQuotes(string text, char separator)
    {
        var start = 0;
        var quoted = false;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '"')
            {
                quoted = !quoted;
            }
            else if (text[index] == separator && !quoted)
            {
                yield return text[start..index];
                start = index + 1;
            }
        }

        if (start < text.Length)
        {
            yield return text[start..];
        }
    }
}

/// <summary>
/// Unfolds and splits the text of an iCalendar object or a vCard into its property lines, in one pass over the text: a line
/// that starts with a space or a tab continues the line before it.
/// </summary>
internal static class ContentLineReader
{
    /// <summary>The lines of <paramref name="text"/>, or null when one of them has no name or no colon.</summary>
    public static List<ContentLine>? Read(string text)
    {
        var lines = new List<ContentLine>();
        var current = new StringBuilder();
        foreach (var physical in text.Split('\n'))
        {
            var line = physical.EndsWith('\r') ? physical[..^1] : physical;
            if (line.Length > 0 && line[0] is ' ' or '\t')
            {
                current.Append(line, 1, line.Length - 1);
                continue;
            }

            if (current.Length > 0 && !Add(lines, current.ToString()))
            {
                return null;
            }

            current.Clear().Append(line);
        }

        return current.Length == 0 || Add(lines, current.ToString()) ? lines : null;
    }

    /// <summary>One unfolded line split into its name, parameters and value, or null when it has no name or no colon.</summary>
    public static ContentLine? ReadLine(string line)
    {
        // The name ends at the first semicolon or colon. A colon inside a quoted parameter value, as in CN="Doe: John",
        // does not end the parameters.
        var nameEnd = -1;
        var valueStart = -1;
        var quoted = false;
        for (var index = 0; index < line.Length && valueStart < 0; index++)
        {
            var character = line[index];
            if (character == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && character is ';' or ':' && nameEnd < 0)
            {
                nameEnd = index;
                valueStart = character == ':' ? index + 1 : -1;
            }
            else if (!quoted && character == ':')
            {
                valueStart = index + 1;
            }
        }

        if (nameEnd <= 0 || valueStart < 0)
        {
            return null;
        }

        var parameters = valueStart - 1 > nameEnd ? line[(nameEnd + 1)..(valueStart - 1)] : string.Empty;
        return new ContentLine(line[..nameEnd].ToUpperInvariant(), parameters, line[valueStart..]);
    }

    private static bool Add(List<ContentLine> lines, string line)
    {
        if (ReadLine(line) is not { } content)
        {
            return false;
        }

        lines.Add(content);
        return true;
    }
}
