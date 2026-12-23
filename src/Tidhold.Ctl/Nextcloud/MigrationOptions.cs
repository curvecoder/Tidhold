namespace Tidhold.Ctl.Nextcloud;

/// <summary>Settings of <c>tidholdctl import-nextcloud</c> (ADR 0052).</summary>
internal sealed class MigrationOptions
{
    public const string SectionName = "Tidhold:Migration";

    /// <summary>
    /// Where the request for the server is left: the server's <c>Tidhold:Migration:NextcloudImportRequestFile</c> inside its
    /// data directory. The server writes what it did next to it, with the <c>.result</c> extension.
    /// </summary>
    public string NextcloudImportRequestFile { get; init; } = "/var/lib/tidhold/import-nextcloud";

    /// <summary>
    /// Largest request, in bytes, with the calendars and address books it carries. The same as the server's
    /// <c>Tidhold:Migration:MaximumRequestBytes</c>: a larger request would be refused.
    /// </summary>
    public long MaximumRequestBytes { get; init; } = 67_108_864;

    /// <summary>How long the invitation link of a new account works. At most the server's <c>Tidhold:Accounts:InvitationLifetime</c>.</summary>
    public TimeSpan InvitationLinkLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// Largest answer, in bytes, of Nextcloud to a listing: the account, its calendars and address books, or one folder. A
    /// larger answer stops the import, so that a server answering without end cannot exhaust the memory of root.
    /// </summary>
    public long MaximumListingBytes { get; init; } = 16_777_216;

    /// <summary>Deepest folder copied below the home. Deeper folders are reported and left out.</summary>
    public int MaximumFolderDepth { get; init; } = 64;

    /// <summary>Longest wait for Nextcloud to start answering one call. A download then goes on as long as data comes.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromMinutes(2);
}
