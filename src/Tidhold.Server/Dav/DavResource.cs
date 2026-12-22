using Tidhold.Server.Files;

namespace Tidhold.Server.Dav;

/// <summary>A file or folder as a PROPFIND answer describes it.</summary>
/// <param name="Href">Escaped path from the root of the site, ending with <c>/</c> for a folder.</param>
/// <param name="Name">Name shown by the client. Empty for the root.</param>
/// <param name="Length">Bytes of a file, and null for a folder.</param>
/// <param name="Quota">Space used and left, given for the folder the request names.</param>
internal sealed record DavResource(string Href, string Name, bool IsCollection, long? Length, DateTimeOffset ModifiedAt, DavQuota? Quota = null)
{
    /// <summary>Same tag as a download of the file, so a client can tell a changed file from either.</summary>
    public string EntityTag => FileEntityTag.TextOf(ModifiedAt, Length);
}

/// <summary>Bytes used by the account and left to it (RFC 4331).</summary>
internal sealed record DavQuota(long UsedBytes, long AvailableBytes);
