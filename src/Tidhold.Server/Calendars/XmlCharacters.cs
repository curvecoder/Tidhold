using System.Text;
using System.Xml;

namespace Tidhold.Server.Calendars;

/// <summary>
/// The characters XML 1.0 can carry. Events and cards travel inside XML answers, and one character it refuses would stop the
/// answer of the whole collection in the middle.
/// </summary>
internal static class XmlCharacters
{
    /// <summary>Whether XML can carry the whole text.</summary>
    public static bool AreAllAllowed(string text) => FirstRefused(text, 0) < 0;

    /// <summary>The text without the characters XML cannot carry.</summary>
    public static string Keep(string text)
    {
        var refused = FirstRefused(text, 0);
        if (refused < 0)
        {
            return text;
        }

        var kept = new StringBuilder(text.Length);
        var start = 0;
        while (refused >= 0)
        {
            kept.Append(text, start, refused - start);
            start = refused + 1;
            refused = FirstRefused(text, start);
        }

        return kept.Append(text, start, text.Length - start).ToString();
    }

    private static int FirstRefused(string text, int start)
    {
        var index = start;
        while (index < text.Length)
        {
            if (XmlConvert.IsXmlChar(text[index]))
            {
                index++;
            }
            else if (index + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[index + 1], text[index]))
            {
                index += 2;
            }
            else
            {
                return index;
            }
        }

        return -1;
    }
}
