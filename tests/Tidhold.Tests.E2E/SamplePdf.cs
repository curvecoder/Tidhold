using System.Globalization;
using System.Text;

namespace Tidhold.Tests.E2E;

/// <summary>
/// Writes a small valid PDF, one line of text per page. The font is not embedded, as in many real files, so showing it
/// also needs the standard fonts the interface ships.
/// </summary>
internal static class SamplePdf
{
    private const int FirstContentObject = 4;

    public static byte[] WithPages(params string[] lines) => WithPages(lines, padding: 0);

    /// <summary>A document whose pages are far apart in the file, so that reading one page does not bring the next ones.</summary>
    public static byte[] WithHeavyPages(int count, int bytesPerPage) =>
        WithPages([.. Enumerable.Range(1, count).Select(number => $"Page {number}")], bytesPerPage);

    private static byte[] WithPages(string[] lines, int padding)
    {
        // The texts come first and the pages after them, as office programs write them: a reader needs every page before the
        // first text, and finds them together at the end of the file.
        var firstPageObject = FirstContentObject + lines.Length;
        var pages = lines.Select((_, index) => $"{firstPageObject + index} 0 R");
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', pages)}] /Count {lines.Length} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        foreach (var line in lines)
        {
            var text = $"BT /F1 36 Tf 72 700 Td ({line}) Tj ET" + new string(' ', padding);
            objects.Add($"<< /Length {text.Length} >>\nstream\n{text}\nendstream");
        }

        objects.AddRange(lines.Select((_, index) =>
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {FirstContentObject + index} 0 R >>"));
        return Encoding.ASCII.GetBytes(Assemble(objects));
    }

    private static string Assemble(List<string> objects)
    {
        var file = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var index = 0; index < objects.Count; index++)
        {
            offsets.Add(file.Length);
            file.Append(CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }

        var table = file.Length;
        file.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            file.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return file.ToString();
    }
}
