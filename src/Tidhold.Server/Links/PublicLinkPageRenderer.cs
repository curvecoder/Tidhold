using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using Tidhold.Server.Files;

namespace Tidhold.Server.Links;

/// <summary>
/// The HTML of the pages a visitor sees (ADR 0010): no script, every name and path encoded, one stylesheet of the
/// application. Kept apart from the routes so that what reaches the visitor's browser is in one reviewable place.
/// </summary>
internal static class PublicLinkPageRenderer
{
    /// <summary>A page that says one thing, in one paragraph or more. The server's other pages, such as the one of plain HTTP, use it too.</summary>
    public static string Message(LinkPageText t, string title, params string[] paragraphs) =>
        Page(t, title, string.Concat(paragraphs.Select(paragraph => $"<p>{Html(paragraph)}</p>")));

    public static string PasswordForm(LinkPageText t, string token, string? error) =>
        Page(
            t,
            t.T("This link is protected"),
            (error is null ? string.Empty : $"<p class=\"error\" role=\"alert\">{Html(error)}</p>")
            + $"<form method=\"post\" action=\"{Html(LinkUrl(token, "/unlock", null))}\">"
            + $"<label for=\"password\">{Html(t.T("Password"))}</label>"
            + "<input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"off\" required autofocus>"
            + $"<button type=\"submit\">{Html(t.T("Open"))}</button></form>");

    public static string File(LinkPageText t, string token, string? path, FileInfo file, bool playable) =>
        Page(
            t,
            file.Name,
            $"<p class=\"size\">{Html(Size(file.Length))}</p><p class=\"actions\">"
            + (playable ? $"<a class=\"button\" href=\"{Html(LinkUrl(token, "/media", path))}\">{Html(t.T("Open"))}</a>" : string.Empty)
            + $"<a class=\"button\" href=\"{Html(LinkUrl(token, "/download", path))}\" download>{Html(t.T("Download"))}</a></p>");

    /// <summary>The form of a drop link: the visitor picks files and sends them, and sees nothing of the folder (ADR 0032).</summary>
    public static string DropForm(LinkPageText t, string token, string folderName, long remainingBytes, string? error)
    {
        var limit = Size(remainingBytes);
        return Page(
            t,
            folderName,
            $"<p>{Html(t.T("Pick the files to send. You will not see the other files of this folder."))}</p>"
            + (error is null ? string.Empty : $"<p class=\"error\" role=\"alert\">{Html(error)}</p>")
            + $"<form method=\"post\" enctype=\"multipart/form-data\" action=\"{Html(LinkUrl(token, "/drop", null))}\">"
            + $"<label for=\"files\">{Html(t.T("Files"))}</label>"
            + "<input id=\"files\" name=\"files\" type=\"file\" multiple required>"
            + $"<p class=\"size\">{Html(t.T($"Up to {limit} in all."))}</p>"
            + $"<button type=\"submit\">{Html(t.T("Send"))}</button></form>");
    }

    /// <summary>What a drop link received in one send: only the names the visitor gave, never the folder's other files.</summary>
    public static string Received(LinkPageText t, string token, IReadOnlyList<string> names)
    {
        var body = new StringBuilder();
        body.Append(CultureInfo.InvariantCulture, $"<p>{Html(t.T($"{names.Count} files received."))}</p><ul class=\"entries\">");
        foreach (var name in names)
        {
            body.Append(CultureInfo.InvariantCulture, $"<li class=\"file\">{Html(name)}</li>");
        }

        body.Append(CultureInfo.InvariantCulture, $"</ul><p><a class=\"button\" href=\"{Html(LinkUrl(token, string.Empty, null))}\">{Html(t.T("Send more files"))}</a></p>");
        return Page(t, t.T("Thank you"), body.ToString());
    }

    public static string Folder(LinkPageText t, string token, RelativePath path, string title, IReadOnlyList<FileEntry> entries, bool truncated, LinkFileKinds kinds)
    {
        var body = new StringBuilder();
        if (!path.IsRoot)
        {
            body.Append(CultureInfo.InvariantCulture, $"<p><a href=\"{Html(LinkUrl(token, string.Empty, path.Parent.IsRoot ? null : path.Parent.Value))}\">{Html(t.T("Up"))}</a></p>");
        }

        body.Append(CultureInfo.InvariantCulture, $"<p><a class=\"button\" href=\"{Html(LinkUrl(token, "/archive", path.IsRoot ? null : path.Value))}\" download>{Html(t.T("Download the folder (.zip)"))}</a></p>");
        body.Append("<ul class=\"entries\">");
        foreach (var entry in entries)
        {
            var entryPath = path.IsRoot ? entry.Name : $"{path.Value}/{entry.Name}";
            body.Append(Entry(t, token, entry, entryPath, kinds));
        }

        body.Append("</ul>");
        if (entries.Count == 0)
        {
            body.Append(CultureInfo.InvariantCulture, $"<p>{Html(t.T("This folder is empty."))}</p>");
        }

        if (truncated)
        {
            body.Append(CultureInfo.InvariantCulture, $"<p>{Html(t.T("Only the first entries are shown."))}</p>");
        }

        return Page(t, title, body.ToString());
    }

    // A photo shows its thumbnail. A file the browser plays opens in place, with its download beside it.
    private static string Entry(LinkPageText t, string token, FileEntry entry, string entryPath, LinkFileKinds kinds)
    {
        if (entry.IsFolder)
        {
            return $"<li class=\"folder\"><a href=\"{Html(LinkUrl(token, string.Empty, entryPath))}\">{Html(entry.Name)}</a></li>";
        }

        var size = entry.Size is { } bytes ? $" <span class=\"size\">{Html(Size(bytes))}</span>" : string.Empty;
        var thumbnail = kinds.HasThumbnail(entry.Name)
            ? $"<img class=\"thumb\" src=\"{Html(LinkUrl(token, "/thumbnail", entryPath))}\" alt=\"\" loading=\"lazy\">"
            : string.Empty;
        var download = LinkUrl(token, "/download", entryPath);
        if (!kinds.CanPlay(entry.Name))
        {
            return $"<li class=\"file\"><a href=\"{Html(download)}\">{thumbnail}{Html(entry.Name)}</a>{size}</li>";
        }

        return $"<li class=\"file\"><a href=\"{Html(LinkUrl(token, "/media", entryPath))}\">{thumbnail}{Html(entry.Name)}</a>{size}"
            + $" <a class=\"download\" href=\"{Html(download)}\" download>{Html(t.T("Download"))}</a></li>";
    }

    private static string Page(LinkPageText t, string title, string body) =>
        $"<!doctype html><html lang=\"{Html(t.Language)}\"><head><meta charset=\"utf-8\">"
        + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
        + "<meta name=\"referrer\" content=\"no-referrer\">"
        + $"<title>{Html(title)} · Tidhold</title>"
        + "<link rel=\"stylesheet\" href=\"/public-link.css\"></head>"
        + "<body><p class=\"brand\"><span class=\"mark\" aria-hidden=\"true\"></span>Tidhold</p>"
        + $"<main><h1>{Html(title)}</h1>{body}</main></body></html>";

    private static string LinkUrl(string token, string suffix, string? path) =>
        $"/s/{UrlEncoder.Default.Encode(token)}{suffix}{(path is null ? string.Empty : $"?path={UrlEncoder.Default.Encode(path)}")}";

    private static string Html(string text) => HtmlEncoder.Default.Encode(text);

    private static string Size(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB"];
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes.ToString(CultureInfo.InvariantCulture)} bytes" : $"{value.ToString("0.#", CultureInfo.InvariantCulture)} {units[unit]}";
    }
}
