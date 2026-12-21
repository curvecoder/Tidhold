namespace Tidhold.Server.Chat;

/// <summary>What a message of a conversation is: written by a member, or a notice of a change of members (ADR 0038).</summary>
internal enum ChatMessageKind
{
    Text,
    Left,
    Rejoined,
    Removed,
    Invited,
}

/// <summary>A message of a conversation.</summary>
internal sealed class ChatMessage
{
    /// <summary>Grows with every message, so it orders them and pages through them.</summary>
    public long Id { get; set; }

    public Guid ConversationId { get; set; }

    /// <summary>Null once the account that wrote it is deleted: the message stays for the others. For a notice, the account that acted.</summary>
    public Guid? AuthorId { get; set; }

    /// <summary>
    /// Empty for a notice: the interface writes it in the reader's language from the kind and the names, so nothing
    /// translated is stored.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    public DateTimeOffset SentAt { get; set; }

    public ChatMessageKind Kind { get; set; }

    /// <summary>The account a notice of removal or invitation is about, or null once deleted and for the other kinds.</summary>
    public Guid? SubjectId { get; set; }
}

/// <summary>Names of the message kinds in the API.</summary>
internal static class ChatMessageKindName
{
    public static string Of(ChatMessageKind kind) => kind switch
    {
        ChatMessageKind.Text => "text",
        ChatMessageKind.Left => "left",
        ChatMessageKind.Rejoined => "rejoined",
        ChatMessageKind.Removed => "removed",
        ChatMessageKind.Invited => "invited",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A message kind without a name in the API."),
    };
}
