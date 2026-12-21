namespace Tidhold.Server.Chat;

/// <summary>What the interface sends to start a conversation.</summary>
internal sealed record CreateConversationRequest(string? Title = null, IReadOnlyList<Guid>? UserIds = null, IReadOnlyList<Guid>? GroupIds = null);

/// <summary>A message to send.</summary>
internal sealed record SendMessageRequest(string? Text);

/// <summary>Another account of a conversation.</summary>
internal sealed record ChatPerson(Guid Id, string DisplayName);

/// <summary>A message as one member sees it.</summary>
/// <param name="AuthorName">Display name of the author, or null once their account is deleted.</param>
/// <param name="Mine">True for the messages the reader wrote.</param>
internal sealed record ChatMessageView(long Id, Guid ConversationId, string? AuthorName, string Text, DateTimeOffset SentAt, bool Mine);

/// <summary>A conversation in the list of one member.</summary>
internal sealed record ConversationSummary(Guid Id, string? Title, IReadOnlyList<ChatPerson> Members, ChatMessageView? LastMessage, int Unread);

/// <summary>A page of messages, oldest first.</summary>
internal sealed record MessagePage(IReadOnlyList<ChatMessageView> Messages, bool HasMore);
