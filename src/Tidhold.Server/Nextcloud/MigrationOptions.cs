namespace Tidhold.Server.Nextcloud;

/// <summary>Where the server finds the request of <c>tidholdctl import-nextcloud</c>, and how large it may be (ADR 0052).</summary>
internal sealed class MigrationOptions
{
    public const string SectionName = "Tidhold:Migration";

    /// <summary>
    /// Name of the file that <c>tidholdctl import-nextcloud</c> writes in the data directory and the server reads at start, then
    /// deletes. The server writes what it did next to it, with the <c>.result</c> extension.
    /// </summary>
    public string NextcloudImportRequestFile { get; init; } = "import-nextcloud";

    /// <summary>
    /// Largest request read, in bytes. It holds the exported calendars and address books of one account, and the server
    /// reads it whole at its start.
    /// </summary>
    public long MaximumRequestBytes { get; init; } = 67_108_864;
}
