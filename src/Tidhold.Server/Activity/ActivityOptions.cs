using Tidhold.Server.Settings;

namespace Tidhold.Server.Activity;

/// <summary>Settings of the activity feed and of the digests sent to users (section <c>Tidhold:Activity</c>, ADR 0034).</summary>
[AppliesAtOnce]
internal sealed class ActivityOptions
{
    public const string SectionName = "Tidhold:Activity";

    /// <summary>
    /// Time within which files added by the same person to the same folder raise one unread entry instead of adding rows, and
    /// within which the same folder shared again with the same account adds no second entry.
    /// </summary>
    public TimeSpan GroupingWindow { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Time before its end at which a link is reported to its owner as about to expire.</summary>
    public TimeSpan ExpiryNotice { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Days an entry is kept. Older ones are deleted by the scan.</summary>
    public int RetentionDays { get; init; } = 90;

    /// <summary>Most entries the feed returns, newest first.</summary>
    public int MaximumListed { get; init; } = 100;

    /// <summary>Most entries written in one digest. The others are counted in a last line.</summary>
    public int DigestMaximumEntries { get; init; } = 20;

    /// <summary>Links or entries handled by one statement of the scan.</summary>
    public int BatchSize { get; init; } = 500;

    /// <summary>Time between two scans for links about to expire and entries past the retention.</summary>
    [ReadAtStart]
    [WaitedFor]
    public TimeSpan ScanInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Time between two rounds of digests.</summary>
    [ReadAtStart]
    [WaitedFor]
    public TimeSpan DeliveryInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Address of the ntfy server users' digests are posted to, such as <c>https://ntfy.sh</c>. Each user only gives a topic
    /// name, never an address. Empty turns ntfy off for users.
    /// </summary>
    public string NtfyServer { get; init; } = string.Empty;

    /// <summary>
    /// Fewest characters of an ntfy topic. Anyone who knows a topic of a public ntfy server can read what is posted to it, so a
    /// long topic is what keeps a digest private.
    /// </summary>
    public int NtfyTopicMinimumLength { get; init; } = 20;

    /// <summary>Time a confirmation code e-mailed to a new address can be used.</summary>
    public TimeSpan EmailConfirmationLifetime { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Wrong codes after which a confirmation code can no longer be used.</summary>
    public int EmailConfirmationMaximumAttempts { get; init; } = 5;

    /// <summary>Confirmation e-mails an account can have sent in one day (UTC).</summary>
    public int ConfirmationEmailsPerDay { get; init; } = 3;

    /// <summary>Digests one channel sends to one account in one day (UTC). Entries past it wait for the next day.</summary>
    public int DigestsPerDay { get; init; } = 24;

    /// <summary>Failed sends in a row after which a channel gives up the entries it could not deliver.</summary>
    public int MaximumDeliveryAttempts { get; init; } = 10;

    /// <summary>Accounts served in one round of digests, those waiting longest first.</summary>
    public int UsersPerRound { get; init; } = 200;

    /// <summary>Accounts whose digests are sent at the same time, so that a slow channel of one does not hold up the others.</summary>
    public int DeliveryParallelism { get; init; } = 4;

    /// <summary>Time given to writing an entry once the change it tells about is done. Past it the entry is dropped, never the change.</summary>
    public TimeSpan RecordTimeout { get; init; } = TimeSpan.FromSeconds(5);
}
