namespace Tidhold.Sync.Remote;

/// <summary>Text that comes from a server or a disk, made safe to show: a terminal obeys some characters.</summary>
internal static class PlainText
{
    public static string Of(string text) => string.Concat(text.Select(letter => char.IsControl(letter) ? '?' : letter));
}
