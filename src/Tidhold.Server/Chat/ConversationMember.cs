namespace Tidhold.Server.Chat;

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
}
