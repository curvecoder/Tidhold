namespace Tidhold.Server.Files;

/// <summary>The name an entry takes when its own is taken: "report.pdf" becomes "report (2).pdf".</summary>
internal static class NumberedName
{
    /// <summary>A folder, or a name made only of an extension like ".profile", gets the number at its end.</summary>
    public static string Of(string name, int number, bool isFolder)
    {
        var extension = isFolder ? string.Empty : Path.GetExtension(name);
        var stem = name[..^extension.Length];
        return stem.Length == 0 ? $"{name} ({number})" : $"{stem} ({number}){extension}";
    }
}
