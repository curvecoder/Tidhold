using Tidhold.Server.Settings;

namespace Tidhold.Server.Calendars;

/// <summary>Settings of calendars and address books, served over CalDAV and CardDAV (ADR 0045).</summary>
[AppliesAtOnce]
internal sealed class CalendarOptions
{
    public const string SectionName = "Tidhold:Calendars";

    /// <summary>Whether calendars and address books are served. It needs WebDAV switched on as well, for its app passwords.</summary>
    [ReadAtStart]
    public bool Enabled { get; init; } = true;

    /// <summary>Most calendars and address books one account may own, the two made at first use included.</summary>
    public int MaximumCollectionsPerAccount { get; init; } = 50;

    /// <summary>
    /// Most events, tasks or cards one calendar or address book may hold: far more than a family's agenda of many years, few
    /// enough that a full sync stays short.
    /// </summary>
    public int MaximumObjectsPerCollection { get; init; } = 10000;

    /// <summary>
    /// Largest event, task or card a client may store, in bytes: a card with a photo, or an event with a long description,
    /// fits well under it.
    /// </summary>
    public int MaximumObjectBytes { get; init; } = 262144;

    /// <summary>Largest XML body of a request (PROPFIND, PROPPATCH, REPORT), in bytes.</summary>
    public int MaximumRequestBytes { get; init; } = 1048576;

    /// <summary>Most objects one multiget report may ask for.</summary>
    public int MaximumMultigetHrefs { get; init; } = 1000;

    /// <summary>
    /// Most objects one sync report answers. Past it, the answer ends with a token from which the client asks for the rest
    /// (RFC 6578 3.6).
    /// </summary>
    public int MaximumSyncResults { get; init; } = 500;

    /// <summary>
    /// Objects read from the database at once while a report is written: the memory a report holds is bounded by this many
    /// objects of the largest size.
    /// </summary>
    public int ObjectsPerRead { get; init; } = 50;

    /// <summary>
    /// Days the server remembers a deleted object, for clients that sync their changes. A client that comes back later
    /// reads the whole collection again.
    /// </summary>
    public int ChangeRetentionDays { get; init; } = 90;

    /// <summary>The retention of removals as a duration.</summary>
    public TimeSpan ChangeRetention() => TimeSpan.FromDays(ChangeRetentionDays);

    /// <summary>
    /// Largest <c>.ics</c> or <c>.vcf</c> file imported from the interface, in bytes. The file is held in memory while it is
    /// split, so this bounds the memory of an import: years of a family's agenda, or a thousand contacts with photos given by
    /// address, fit well under it.
    /// </summary>
    public int MaximumImportBytes { get; init; } = 10485760;

    /// <summary>Most events, tasks or cards one imported file may hold. A file with more is refused before anything is stored.</summary>
    public int MaximumImportObjects { get; init; } = 10000;

    /// <summary>
    /// Longest text the events of one imported file may take together, in bytes. Each event is stored with its own copy of
    /// the time zones it names, so the events of a file take more room than the file. They are held in memory until stored.
    /// </summary>
    public int MaximumImportTextBytes { get; init; } = 33554432;

    internal PimSplitLimits ImportLimits() => new(MaximumImportObjects, MaximumObjectBytes, MaximumImportTextBytes);

    /// <summary>Most characters of the name of a calendar or an address book.</summary>
    public int NameMaximumLength { get; init; } = 100;
}
