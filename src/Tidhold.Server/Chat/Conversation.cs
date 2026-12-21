namespace Tidhold.Server.Chat;

/// <summary>A conversation between accounts (ADR 0026).</summary>
internal sealed class Conversation
{
    public Guid Id { get; set; }

    /// <summary>Name given at creation, and null for a conversation between two people, named after the other one.</summary>
    public string? Title { get; set; }

    /// <summary>The two account ids of a conversation between two people, smaller first, so that there is only one.</summary>
    public string? DirectKey { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Id of the last message, which orders the list of conversations, and 0 before the first one.</summary>
    public long LastMessageId { get; set; }

    public List<ConversationMember> Members { get; } = [];
}
