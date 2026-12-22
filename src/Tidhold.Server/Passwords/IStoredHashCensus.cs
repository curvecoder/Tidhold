namespace Tidhold.Server.Passwords;

/// <summary>Tells how many stored password hashes are still of the former kind, so the decoy for unknown users costs as much as they do.</summary>
internal interface IStoredHashCensus
{
    /// <summary>The counts, read again from the accounts when the last reading is older than the refresh interval.</summary>
    Task<StoredHashCounts> ReadAsync(CancellationToken cancellationToken);
}
