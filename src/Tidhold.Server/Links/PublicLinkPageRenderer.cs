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
    public static string Message(string title, string text) => Page(title, $"<p>{Html(text)}</p>");

    public static string PasswordForm(string token, string? error) =>
        Page(
            "This link is protected",
            (error is null ? string.Empty : $"<p class=\"error\" role=\"alert\">{Html(error)}</p>")
            + $"<form method=\"post\" action=\"{Html(LinkUrl(token, "/unlock", null))}\">"
            + "<label for=\"password\">Password</label>"
            + "<input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"off\" required autofocus>"
            + "<button type=\"submit\">Open</button></form>");

    public static string File(string token, string? path, FileInfo file) =>
        Page(
            file.Name,
            $"<p class=\"size\">{Html(Size(file.Length))}</p>"
            + $"<p><a class=\"button\" href=\"{Html(LinkUrl(token, "/download", path))}\" download>Download</a></p>");

    public static string Folder(string token, RelativePath path, string title, IReadOnlyList<FileEntry> entries, bool truncated)
    {
        var body = new StringBuilder();
        if (!path.IsRoot)
        {
            body.Append(CultureInfo.InvariantCulture, $"<p><a href=\"{Html(LinkUrl(token, string.Empty, path.Parent.IsRoot ? null : path.Parent.Value))}\">Up</a></p>");
        }

        body.Append(CultureInfo.InvariantCulture, $"<p><a class=\"button\" href=\"{Html(LinkUrl(token, "/archive", path.IsRoot ? null : path.Value))}\" download>Download the folder (.zip)</a></p>");
        body.Append("<ul class=\"entries\">");
        foreach (var entry in entries)
        {
            var entryPath = path.IsRoot ? entry.Name : $"{path.Value}/{entry.Name}";
            var href = entry.IsFolder ? LinkUrl(token, string.Empty, entryPath) : LinkUrl(token, "/download", entryPath);
            var size = entry.Size is { } bytes ? $" <span class=\"size\">{Html(Size(bytes))}</span>" : string.Empty;
            body.Append(CultureInfo.InvariantCulture, $"<li class=\"{(entry.IsFolder ? "folder" : "file")}\"><a href=\"{Html(href)}\">{Html(entry.Name)}</a>{size}</li>");
        }

        body.Append("</ul>");
        if (entries.Count == 0)
        {
            body.Append("<p>This folder is empty.</p>");
        }

        if (truncated)
        {
            body.Append("<p>Only the first entries are shown.</p>");
        }

        return Page(title, body.ToString());
    }

    private static string Page(string title, string body) =>
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">"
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
