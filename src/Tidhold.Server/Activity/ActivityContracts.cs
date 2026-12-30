namespace Tidhold.Server.Activity;

/// <summary>The caller's newest entries and how many of all their entries are unread.</summary>
internal sealed record ActivityFeed(IReadOnlyList<ActivityItem> Entries, int Unread);

/// <summary>One entry of the feed, as the interface shows it.</summary>
/// <param name="Kind"><c>shared</c>, <c>files-added</c>, <c>drop-received</c> or <c>link-expiring</c>.</param>
/// <param name="Actor">Display name of the account that acted, or null.</param>
/// <param name="Target">Folder or link the entry is about, named as the caller knows it.</param>
/// <param name="Person">The person or group removed from a share, or null.</param>
internal sealed record ActivityItem(long Id, string Kind, string? Actor, string Target, int Count, DateTimeOffset CreatedAt, bool Read, string? Person)
{
    public static ActivityItem Of(ActivityEntry entry) =>
        new(entry.Id, ActivityKindName.Of(entry), entry.Actor, entry.Target, entry.Count, entry.CreatedAt, entry.ReadAt is not null, entry.Person);
}

/// <summary>Where the caller's digests go, and which channels the server can use.</summary>
/// <param name="Email">The confirmed address digests are e-mailed to, or null.</param>
/// <param name="PendingEmail">An address waiting for the code mailed to it, or null.</param>
internal sealed record ActivityDelivery(string? Email, string? PendingEmail, string? NtfyTopic, bool EmailAvailable, bool NtfyAvailable, int NtfyTopicMinimumLength);

/// <summary>The caller's choices. An empty value stops that channel.</summary>
internal sealed record DeliveryRequest(string? Email, string? NtfyTopic);

/// <summary>The code mailed to the address waiting for confirmation.</summary>
internal sealed record ConfirmationRequest(string? Code);
