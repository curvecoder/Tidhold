using System.Text;

namespace Tidhold.Packaging;

/// <summary>A file of a release that holds a path or a word of the machine that built it.</summary>
/// <param name="File">The file, relative to the folder that was scanned, with forward slashes.</param>
/// <param name="Term">The path or word found in it, as it was given.</param>
public sealed record ReleaseTrace(string File, string Term);

/// <summary>
/// Finds the paths and words of the build machine left in the files of a release (ADR 0017). Compilers write source
/// paths into binaries and debug files in UTF-8 or UTF-16, with either kind of slash, so each term is looked for in
/// both encodings, with both slashes and without regard to case. The terms come from the publishing script, never
/// from the repository, so that the words being kept out of a release are not themselves published.
/// </summary>
public static class ReleaseTraceScanner
{
    /// <summary>Reads every file below <paramref name="folder"/> and returns, for each, the first term it holds.</summary>
    public static async Task<IReadOnlyList<ReleaseTrace>> FindAsync(string folder, IReadOnlyList<string> terms, CancellationToken cancellationToken)
    {
        var patterns = terms.Where(term => term.Length > 0).Select(term => (Term: term, Bytes: Patterns(term))).ToList();
        var traces = new List<ReleaseTrace>();
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var content = Lower(await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false));
            var found = patterns.FirstOrDefault(pattern => pattern.Bytes.Exists(bytes => content.AsSpan().IndexOf(bytes) >= 0));
            if (found.Term is not null)
            {
                traces.Add(new ReleaseTrace(Path.GetRelativePath(folder, file).Replace('\\', '/'), found.Term));
            }
        }

        return traces;
    }

    private static List<byte[]> Patterns(string term)
    {
        var lowered = term.ToLowerInvariant();
        string[] spellings = [lowered, lowered.Replace('\\', '/'), lowered.Replace('/', '\\')];
        return spellings.Distinct(StringComparer.Ordinal)
            .SelectMany(spelling => new[] { Encoding.UTF8.GetBytes(spelling), Encoding.Unicode.GetBytes(spelling) })
            .ToList();
    }

    // Only ASCII letters are folded: the terms are paths and names, and a folded byte of a multi-byte character would
    // change its meaning.
    private static byte[] Lower(byte[] content)
    {
        for (var index = 0; index < content.Length; index++)
        {
            if (content[index] is >= (byte)'A' and <= (byte)'Z')
            {
                content[index] = (byte)(content[index] + ('a' - 'A'));
            }
        }

        return content;
    }
}
