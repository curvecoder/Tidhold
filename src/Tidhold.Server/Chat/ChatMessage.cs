namespace Tidhold.Server.Chat;

/// <summary>A message of a conversation.</summary>
internal sealed class ChatMessage
{
    /// <summary>Grows with every message, so it orders them and pages through them.</summary>
    public long Id { get; set; }

    public Guid ConversationId { get; set; }

    /// <summary>Null once the account that wrote it is deleted: the message stays for the others.</summary>
    public Guid? AuthorId { get; set; }

    public string Text { get; set; } = string.Empty;

    public DateTimeOffset SentAt { get; set; }
}
