using System.Globalization;
using System.Text;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>
/// Writes a request as a <c>.http</c> file, which Visual Studio, Rider and the REST Client of VS Code send again. The
/// credentials are variables the reader fills in: the file never holds an app password or a session cookie.
/// </summary>
internal static class DavReplayFile
{
    public const string FilesCredentialVariable = "{{filesAuthorization}}";
    public const string CalendarsCredentialVariable = "{{calendarsAuthorization}}";
    private const string Redacted = "[redacted]";

    /// <summary>Writes a request as an HTTP file that replays it, with the credentials replaced by variables.</summary>
    /// <param name="bodyFile">Name of the file beside it that holds the body, or null when the request has none.</param>
    public static string Format(DavRequest request, string origin, string title, string? bodyFile)
    {
        var text = new StringBuilder();
        text.Append("# ").Append(title).Append(", request ").Append(request.Number.ToString(CultureInfo.InvariantCulture)).Append(" of the run, aimed at ").AppendLine(request.Route);
        text.AppendLine("# Replace [redacted] with the word Basic, a space and the Base64 of <user name>:<app password>, an app password of that scope.");
        text.Append("@origin = ").AppendLine(origin);
        text.Append("@filesAuthorization = ").AppendLine(Redacted);
        text.Append("@calendarsAuthorization = ").AppendLine(Redacted).AppendLine();
        text.Append(request.Method).Append(" {{origin}}").AppendLine(request.Path);
        if (AuthorizationOf(request) is { } authorization)
        {
            text.Append("Authorization: ").AppendLine(authorization);
        }

        foreach (var header in request.Headers)
        {
            text.Append(header.Name).Append(": ").AppendLine(IsSecret(header.Name) ? Redacted : header.Value);
        }

        if (bodyFile is not null)
        {
            text.AppendLine().Append("< ./").AppendLine(bodyFile);
        }

        return text.ToString();
    }

    private static string? AuthorizationOf(DavRequest request) => request.Credential switch
    {
        DavCredential.Files => FilesCredentialVariable,
        DavCredential.Calendars => CalendarsCredentialVariable,
        DavCredential.Broken => request.BrokenAuthorization,
        _ => null,
    };

    // The generator never puts credentials among the headers. This guards the files against a later change that would.
    private static bool IsSecret(string name) =>
        string.Equals(name, "Authorization", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "Cookie", StringComparison.OrdinalIgnoreCase);
}
