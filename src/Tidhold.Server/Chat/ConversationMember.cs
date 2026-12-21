namespace Tidhold.Server.Chat;

/// <summary>An account in a conversation, and how far it has read.</summary>
internal sealed class ConversationMember
{
    public Guid ConversationId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Id of the last message read. Later messages from others count as unread.</summary>
    public long LastReadMessageId { get; set; }
}
