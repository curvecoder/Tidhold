namespace Tidhold.Server.Chat;

/// <summary>Where an account stands in a conversation (ADR 0038).</summary>
internal enum ConversationMemberState
{
    /// <summary>Reads, writes and receives the conversation.</summary>
    Active,

    /// <summary>Left a group conversation and may come back alone.</summary>
    Left,

    /// <summary>Removed by the creator, and back only when a member invites them again.</summary>
    Removed,
}

/// <summary>An account in a conversation, and how far it has read.</summary>
internal sealed class ConversationMember
{
    public Guid ConversationId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Id of the last message read. Later messages from others count as unread.</summary>
    public long LastReadMessageId { get; set; }

    /// <summary>
    /// True once the member hid the conversation from their list. The next message shows it again: a member stays in a
    /// conversation and keeps receiving it (ADR 0036).
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>Only an active member reads the conversation. The row stays after leaving or removal, so the way back is known.</summary>
    public ConversationMemberState State { get; set; }

    /// <summary>When the member left or was removed, which orders the conversations they left. Null while active.</summary>
    public DateTimeOffset? LeftAt { get; set; }
}
