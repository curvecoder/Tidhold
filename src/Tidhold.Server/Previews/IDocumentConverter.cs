namespace Tidhold.Server.Previews;

/// <summary>Turns an office document into a PDF.</summary>
internal interface IDocumentConverter
{
    /// <summary>Writes the PDF of <paramref name="source"/> to <paramref name="target"/>, and false when the document could not be converted.</summary>
    Task<bool> ConvertAsync(FileInfo source, string target, CancellationToken cancellationToken);
}
