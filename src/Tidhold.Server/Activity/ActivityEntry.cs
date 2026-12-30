namespace Tidhold.Server.Activity;

/// <summary>What happened, as the feed and the digests tell it (ADR 0034).</summary>
internal enum ActivityKind
{
    /// <summary>Someone gave the recipient a right on a share, directly or through a group.</summary>
    Shared = 1,

    /// <summary>Someone other than the owner added files into a shared folder of the recipient.</summary>
    FilesAdded = 2,

    /// <summary>Visitors sent files through a drop link of the recipient.</summary>
    DropReceived = 3,

    /// <summary>A link of the recipient expires within <see cref="ActivityOptions.ExpiryNotice"/>.</summary>
    LinkExpiring = 4,

    /// <summary>Another administrator changed a sensitive setting (ADR 0037). The target is the setting's key.</summary>
    SettingChanged = 5,

    /// <summary>
    /// Another administrator, or tidholdctl, changed an allowed networks list (ADR 0039). The target names the list:
    /// <c>administration</c> or <c>signed-in-area</c>.
    /// </summary>
    AllowedNetworksChanged = 6,

    /// <summary>The server banned an address after repeated sign-in lockouts (ADR 0039). The target is the banned network.</summary>
    AddressBanned = 7,

    /// <summary>tidholdctl put the server in lockdown (ADR 0040). The actor is tidholdctl, the target is empty.</summary>
    LockdownStarted = 8,

    /// <summary>Another administrator, or tidholdctl, lifted the lockdown (ADR 0040). The target is empty.</summary>
    LockdownLifted = 9,

    /// <summary>
    /// Someone took back an administrator account with the recovery link of tidholdctl (ADR 0040). The target is the user name
    /// of that account.
    /// </summary>
    AdministratorRecovered = 10,
}

/// <summary>How a share ended, and for whom the line is written (ADR 0078).</summary>
internal enum ShareEnd
{
    /// <summary>The entry is not about the end of a share.</summary>
    None = 0,

    /// <summary>The recipient can no longer open the share: it was stopped, or their right was taken back.</summary>
    ForYou = 1,

    /// <summary>The share of the recipient was stopped.</summary>
    Owned = 2,

    /// <summary>A person or a group was removed from the share of the recipient.</summary>
    PersonRemoved = 3,

    /// <summary>What was shared with the recipient was deleted.</summary>
    DeletedForYou = 4,

    /// <summary>What the recipient shared was deleted.</summary>
    DeletedOwned = 5,
}

/// <summary>One line of a user's activity feed.</summary>
internal sealed class ActivityEntry
{
    /// <summary>Grows with every entry, so it orders the feed and bounds what a digest marks as delivered.</summary>
    public long Id { get; set; }

    public Guid RecipientId { get; set; }

    public ActivityKind Kind { get; set; }

    /// <summary>Display name of the account that acted, as it was then, or null when a visitor or the server acted.</summary>
    public string? Actor { get; set; }

    /// <summary>Folder or link the entry is about, named as the recipient knows it.</summary>
    public string Target { get; set; } = string.Empty;

    /// <summary>
    /// Whether <see cref="Target"/> is a file shared on its own: a <see cref="ActivityKind.FilesAdded"/> entry then says that it was
    /// changed (ADR 0066). Not a kind of its own: after a rollback, the previous release would not know it and could not show the feed.
    /// </summary>
    public bool TargetIsFile { get; set; }

    /// <summary>
    /// Whether the change of <see cref="Target"/> was refused because it is a protected folder (ADR 0076). A mark on
    /// <see cref="ActivityKind.FilesAdded"/> and not a kind of its own, for the same reason as <see cref="TargetIsFile"/>.
    /// </summary>
    public bool WasRefused { get; set; }

    /// <summary>
    /// How the share <see cref="Target"/> names ended. A mark on <see cref="ActivityKind.FilesAdded"/> and not a kind of its own,
    /// for the same reason as <see cref="TargetIsFile"/>.
    /// </summary>
    public ShareEnd ShareEnd { get; set; }

    /// <summary>The person or group removed from a share, as they were named then, or null.</summary>
    public string? Person { get; set; }

    /// <summary>Files the entry stands for. Repeated additions within the grouping window raise it instead of adding rows.</summary>
    public int Count { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }

    /// <summary>When a digest took the entry, or when it was set aside because its recipient chose no channel.</summary>
    public DateTimeOffset? DeliveredAt { get; set; }
}

/// <summary>Names of the kinds in the API, which the interface turns into sentences.</summary>
internal static class ActivityKindName
{
    public static string Of(ActivityEntry entry) => entry switch
    {
        { ShareEnd: not ShareEnd.None } => Of(entry.ShareEnd),
        { WasRefused: true } => "protected-change-refused",
        { Kind: ActivityKind.FilesAdded, TargetIsFile: true } => "file-changed",
        _ => Of(entry.Kind),
    };

    private static string Of(ShareEnd end) => end switch
    {
        ShareEnd.ForYou => "share-ended",
        ShareEnd.Owned => "own-share-ended",
        ShareEnd.PersonRemoved => "share-person-removed",
        ShareEnd.DeletedForYou => "shared-entry-deleted",
        ShareEnd.DeletedOwned => "own-shared-entry-deleted",
        _ => throw new ArgumentOutOfRangeException(nameof(end), end, "An end of a share without a name in the API."),
    };

    private static string Of(ActivityKind kind) => kind switch
    {
        ActivityKind.Shared => "shared",
        ActivityKind.FilesAdded => "files-added",
        ActivityKind.DropReceived => "drop-received",
        ActivityKind.LinkExpiring => "link-expiring",
        ActivityKind.SettingChanged => "setting-changed",
        ActivityKind.AllowedNetworksChanged => "allowed-networks-changed",
        ActivityKind.AddressBanned => "address-banned",
        ActivityKind.LockdownStarted => "lockdown-started",
        ActivityKind.LockdownLifted => "lockdown-lifted",
        ActivityKind.AdministratorRecovered => "administrator-recovered",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "An activity kind without a name in the API."),
    };
}
