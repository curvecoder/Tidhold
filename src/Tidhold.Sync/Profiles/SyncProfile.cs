using System.Net;
using System.Text.Json;
using FileForge.IO;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Profiles;

/// <summary>One folder of the computer synchronised with one account.</summary>
/// <param name="Server">Address of the server, which ends with a slash.</param>
/// <param name="UserName">User name in Tidhold.</param>
/// <param name="Folder">Folder of the computer, in full form.</param>
/// <param name="Computer">Name of the computer in the names of conflicts.</param>
internal sealed record SyncProfile(Uri Server, string UserName, string Folder, string Computer)
{
    /// <summary>Folders of the server the user leaves out, by their path.</summary>
    public IReadOnlyList<string> ExcludedFolders { get; init; } = [];

    /// <summary>Name of the profile when none is given.</summary>
    public const string DefaultName = "main";

    /// <summary>Whether a text can name a profile, and thus a file.</summary>
    public static bool IsName(string name) => name.Length is > 0 and <= 40 && name.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_');

    /// <summary>
    /// Reads the address of a server. Only HTTPS is accepted, since the password goes with each request, except on the
    /// computer itself.
    /// </summary>
    public static (Uri? Server, LinkProblem? Problem) ReadServer(string text)
    {
        var address = text.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal) ? text : Uri.UriSchemeHttps + Uri.SchemeDelimiter + text;
        if (!Uri.TryCreate($"{address.TrimEnd('/')}/", UriKind.Absolute, out var server) || server.Host.Length == 0 || server.UserInfo.Length > 0 || server.Query.Length > 0)
        {
            return (null, new LinkProblem(LinkProblemKind.ServerNotValid, text));
        }

        var isLocal = server.IsLoopback || (IPAddress.TryParse(server.Host, out var ip) && IPAddress.IsLoopback(ip));
        return string.Equals(server.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || (isLocal && string.Equals(server.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
            ? (server, null)
            : (null, new LinkProblem(LinkProblemKind.ServerNotProtected, text));
    }

    /// <summary>
    /// Reads the folder to synchronise. A whole disk, the user's home and the client's own folders are refused: they hold
    /// files that programs change all the time, or that must not leave the computer.
    /// </summary>
    public static (string? Folder, LinkProblem? Problem) ReadFolder(string text, SyncPlaces places)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, new LinkProblem(LinkProblemKind.FolderMissing));
        }

        var given = Path.TrimEndingDirectorySeparator(Path.GetFullPath(text));
        if (new DirectoryInfo(given).LinkTarget is not null)
        {
            return (null, new LinkProblem(LinkProblemKind.FolderIsLink, given));
        }

        // Kept without any link on the way: a disk mounted inside is recognised by its real path.
        var folder = LinkResolver.Resolve(given);
        string[] refused = [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), places.Configuration, places.Data];
        if (string.Equals(Path.GetPathRoot(folder), folder, StringComparison.OrdinalIgnoreCase) || refused.Where(place => place.Length > 0).Any(place => Holds(folder, LinkResolver.Resolve(place))))
        {
            return (null, new LinkProblem(LinkProblemKind.FolderTooWide, folder));
        }

        // Two links that share files would each take the work of the other for the user's.
        for (var above = Path.GetDirectoryName(folder); above is not null; above = Path.GetDirectoryName(above))
        {
            if (Directory.Exists(Path.Combine(above, SyncFolder.OwnFolderName)))
            {
                return (null, new LinkProblem(LinkProblemKind.FolderInsideAnother, folder, above));
            }
        }

        return (folder, null);
    }

    public static async Task<SyncProfile?> LoadAsync(string file, CancellationToken cancellationToken)
    {
        if (!File.Exists(file))
        {
            return null;
        }

        var stream = File.OpenRead(file);
        await using (stream.ConfigureAwait(false))
        {
            return await JsonSerializer.DeserializeAsync<SyncProfile>(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The folder of another profile that holds this one or is inside it, or null.</summary>
    public static async Task<string?> FindOverlapAsync(string folder, SyncPlaces places, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(places.Profiles))
        {
            return null;
        }

        foreach (var file in Directory.EnumerateFiles(places.Profiles, "*.json"))
        {
            if (await LoadAsync(file, cancellationToken).ConfigureAwait(false) is { } other && (Holds(folder, other.Folder) || Holds(other.Folder, folder)))
            {
                return other.Folder;
            }
        }

        return null;
    }

    public Task SaveAsync(string file, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? ".");
        return AtomicFileWriter.WriteAllTextAsync(file, JsonSerializer.Serialize(this), cancellationToken: cancellationToken);
    }

    private static bool Holds(string folder, string place)
    {
        var relative = Path.GetRelativePath(folder, Path.GetFullPath(place));
        return !Path.IsPathRooted(relative) && relative is not ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
