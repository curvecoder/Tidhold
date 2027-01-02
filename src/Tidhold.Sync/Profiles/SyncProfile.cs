using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using FileForge.IO;
using Tidhold.Sync.Local;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Profiles;

/// <summary>One folder of the computer synchronised with one account.</summary>
/// <param name="Server">Address of the server, which ends with a slash.</param>
/// <param name="UserName">User name in Tidhold.</param>
/// <param name="Folder">Folder of the computer, in full form, or empty for a main link whose folder was removed. It still keeps the account.</param>
/// <param name="Computer">Name of the computer in the names of conflicts.</param>
internal sealed record SyncProfile(Uri Server, string UserName, string Folder, string Computer)
{
    /// <summary>Main link this one was added to, or empty when it is a main link itself (ADR 0061).</summary>
    public string Main { get; init; } = string.Empty;

    /// <summary>Whether it synchronises anything (ADR 0063).</summary>
    [JsonIgnore]
    public bool HasFolder => Folder.Length > 0;

    /// <summary>Folder of Tidhold that goes with this one, or empty for all the files the password opens.</summary>
    public string RemoteFolder { get; init; } = string.Empty;

    /// <summary>The share the files of Tidhold are in, or null for the account's own files (ADR 0067). A link keeps the one it was made with.</summary>
    public Guid? Share { get; init; }

    /// <summary>Name of the share when the link was made, for the user.</summary>
    public string ShareLabel { get; init; } = string.Empty;

    /// <summary>The only files of the folder that are synchronised, or none when all are.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>Files and folders of the server the user leaves out, by their path from <see cref="RemoteFolder"/>.</summary>
    public IReadOnlyList<string> ExcludedFolders { get; init; } = [];

    /// <summary>The filters that mean the same in another folder. A path does not.</summary>
    public IReadOnlyList<ExclusionFilter> ReadFiltersForAll() => [.. Filters.Where(filter => filter.IsName)];

    /// <summary>The same link, which leaves out more.</summary>
    public SyncProfile LeaveOutToo(LeftOutChoices more) => this with
    {
        ExcludedFolders = [.. ExcludedFolders.Union(more.Paths, StringComparer.OrdinalIgnoreCase)],
        Filters = [.. Filters.Union(more.Filters)],
    };

    /// <summary>Patterns of the files and folders the user leaves out, wherever they are (ADR 0069).</summary>
    public IReadOnlyList<ExclusionFilter> Filters { get; init; } = [];

    /// <summary>Under which number Tidhold keeps this computer, in the main link alone (ADR 0082). Empty until it does.</summary>
    public Guid ComputerId { get; init; }

    /// <summary>Under which number the other computers of the account find what this link leaves out (ADR 0080). Empty until it is told.</summary>
    public Guid ChoicesId { get; init; }

    /// <summary>What it last had in common with the server, or null before the first exchange.</summary>
    public SharedChoices? Shared { get; init; }

    /// <summary>Whether the link leaves out the same as those of the other computers that say so too.</summary>
    public bool HasSameChoices { get; init; }

    /// <summary>The last change made on another computer that the user looked at, by the clock of the server.</summary>
    public DateTimeOffset ChoicesSeenAt { get; init; }

    /// <summary>Files left alone that the user no longer wants to be told of (ADR 0070).</summary>
    public IReadOnlyList<IgnoredProblem> Ignored { get; init; } = [];

    // A round may save its link while another one is added: read in between, a file on its way would be refused or missing.
    private static readonly SemaphoreSlim Access = new(1, 1);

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
    /// Reads the folder to synchronise. The disk of the system, the user's home and the client's own folders are refused: they hold
    /// files that programs change all the time, or that must not leave the computer.
    /// </summary>
    /// <param name="text">What the user gave.</param>
    /// <param name="places">Folders of the client.</param>
    /// <param name="isForFiles">Whether only some files of it are synchronised. The rest is then never read.</param>
    public static (string? Folder, LinkProblem? Problem) ReadFolder(string text, SyncPlaces places, bool isForFiles = false)
    {
        // No system has a path with that letter, and reading one would throw.
        if (string.IsNullOrWhiteSpace(text) || text.Contains('\0', StringComparison.Ordinal))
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
        if (new[] { places.Configuration, places.Data }.Where(place => place.Length > 0).Any(place => Holds(LinkResolver.Resolve(place), folder)))
        {
            return (null, new LinkProblem(LinkProblemKind.FolderIsOwn, folder));
        }

        string[] refused = [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.Windows), places.Configuration, places.Data];
        if (isForFiles)
        {
            return (folder, null);
        }

        if (refused.Where(place => place.Length > 0).Any(place => Holds(folder, LinkResolver.Resolve(place))))
        {
            return (null, new LinkProblem(LinkProblemKind.FolderTooWide, folder));
        }

        return (folder, null);
    }

    /// <summary>
    /// The folder above this one that another user or another program already synchronises, or null. Two links that share
    /// files would each take the work of the other for the user's. Those of this user leave each other their files.
    /// </summary>
    public static async Task<string?> FindAboveAsync(string folder, SyncPlaces places, CancellationToken cancellationToken)
    {
        var own = (await LoadAllAsync(places, cancellationToken).ConfigureAwait(false)).Select(link => link.Profile.Folder).ToList();
        for (var above = Path.GetDirectoryName(folder); above is not null; above = Path.GetDirectoryName(above))
        {
            if (SyncFolder.IsLinked(above) && !own.Contains(above, StringComparer.OrdinalIgnoreCase))
            {
                return above;
            }
        }

        return null;
    }

    /// <summary>Every link of this user that has a folder, with its name.</summary>
    public static async Task<IReadOnlyList<(string Name, SyncProfile Profile)>> LoadAllAsync(SyncPlaces places, CancellationToken cancellationToken)
    {
        // Also while the files are listed: a file being replaced is missing from the list for an instant.
        await Access.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var links = new List<(string, SyncProfile)>();
            foreach (var (name, file) in places.ProfileFiles())
            {
                // A link that was passed over would go on with files that another one takes.
                var profile = await ReadAsync(file, cancellationToken).ConfigureAwait(false) ?? throw new IOException($"The link {file} cannot be read. Try again.");
                if (profile.HasFolder)
                {
                    links.Add((name, profile));
                }
            }

            return links;
        }
        finally
        {
            Access.Release();
        }
    }

    public static async Task<SyncProfile?> LoadAsync(string file, CancellationToken cancellationToken)
    {
        await Access.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ReadAsync(file, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Access.Release();
        }
    }

    /// <summary>
    /// Changes a link that may be open, and returns it, or null when there is none. Its round may do the same at any time:
    /// what one keeps must not undo what the other did.
    /// </summary>
    public static async Task<SyncProfile?> UpdateAsync(string file, Func<SyncProfile, SyncProfile> change, CancellationToken cancellationToken)
    {
        await Access.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await ReadAsync(file, cancellationToken).ConfigureAwait(false) is not { } profile)
            {
                return null;
            }

            var changed = change(profile);
            await changed.WriteAsync(file, cancellationToken).ConfigureAwait(false);
            return changed;
        }
        finally
        {
            Access.Release();
        }
    }

    private static async Task<SyncProfile?> ReadAsync(string file, CancellationToken cancellationToken)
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

    /// <summary>Whether another link has this very folder. Each keeps its own marks there, and there is room for one.</summary>
    /// <param name="folder">Folder to look at.</param>
    /// <param name="places">Folders of the client.</param>
    /// <param name="except">Name of the link that changes, or empty.</param>
    /// <param name="cancellationToken">Gives up the search.</param>
    public static async Task<string?> FindSameAsync(string folder, SyncPlaces places, string except, CancellationToken cancellationToken) =>
        (await LoadAllAsync(places, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(link => !string.Equals(link.Name, except, StringComparison.Ordinal) && Holds(link.Profile.Folder, folder) && Holds(folder, link.Profile.Folder)).Profile?.Folder;

    /// <summary>The folder of a link that holds this one or is inside it, or null.</summary>
    /// <param name="folder">Folder to look at.</param>
    /// <param name="places">Folders of the client.</param>
    /// <param name="cancellationToken">Gives up the search.</param>
    public static async Task<string?> FindOverlapAsync(string folder, SyncPlaces places, CancellationToken cancellationToken)
    {
        foreach (var (_, other) in await LoadAllAsync(places, cancellationToken).ConfigureAwait(false))
        {
            // Followed files are at the top of their folder: another link may lie below, but not in the same place.
            var isInside = Holds(other.Folder, folder) && (other.Files.Count == 0 || Holds(folder, other.Folder));
            if (isInside || Holds(folder, other.Folder))
            {
                return other.Folder;
            }
        }

        return null;
    }

    public async Task SaveAsync(string file, CancellationToken cancellationToken)
    {
        await Access.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteAsync(file, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Access.Release();
        }
    }

    private Task WriteAsync(string file, CancellationToken cancellationToken)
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
