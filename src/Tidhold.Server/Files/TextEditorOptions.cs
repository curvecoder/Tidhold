using Tidhold.Server.Settings;

namespace Tidhold.Server.Files;

/// <summary>Settings of the text editor of the interface (section <c>Tidhold:TextEditor</c>, ADR 0044).</summary>
[AppliesAtOnce]
internal sealed class TextEditorOptions
{
    public const string SectionName = "Tidhold:TextEditor";

    /// <summary>Largest value of <see cref="MaximumBytes"/>: a browser slows down well before a text area holds more.</summary>
    public const long LargestMaximumBytes = 67_108_864;

    /// <summary>
    /// Extensions of the files the interface opens in its editor, each starting with a dot. The editor shows them as plain
    /// text and renders Markdown without HTML, so a listed type never runs in the browser.
    /// </summary>
    public string[] Extensions { get; set; } = [];

    /// <summary>Largest file the editor opens, in bytes. The whole file is held in the browser while it is edited.</summary>
    public long MaximumBytes { get; init; } = 1_048_576;
}
