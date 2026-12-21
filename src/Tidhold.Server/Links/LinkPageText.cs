using Tidhold.Server.Localization;

namespace Tidhold.Server.Links;

/// <summary>The language of a link page and the translation of its texts, chosen from the visitor's browser (ADR 0031).</summary>
internal sealed record LinkPageText(ServerTexts Texts, string Language)
{
    /// <summary>The English text in the page's language; every text of a link page goes through it, so a test finds them.</summary>
    public string T(string english) => Texts.Translate(english, Language);
}
