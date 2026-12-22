using Tidhold.Server.Groups;

namespace Tidhold.Server.Chat;

/// <summary>What the interface sends to start a conversation.</summary>
internal sealed record CreateConversationRequest(string? Title = null, IReadOnlyList<Guid>? UserIds = null, IReadOnlyList<Guid>? GroupIds = null);

/// <summary>The people and the groups a member brings into a group conversation.</summary>
internal sealed record InviteRequest(IReadOnlyList<Guid>? UserIds = null, IReadOnlyList<Guid>? GroupIds = null);

/// <summary>A message to send.</summary>
internal sealed record SendMessageRequest(string? Text);

/// <summary>Another account, as the caller may see it.</summary>
/// <param name="Presence"><c>online</c>, <c>away</c> or <c>offline</c>, or null when the account hides it or is outside the caller's directory.</param>
/// <param name="IsService">True for the account of a program, such as Home Assistant (ADR 0041).</param>
internal sealed record ChatPerson(Guid Id, string DisplayName, string? Presence, bool IsService = false);

/// <summary>The people the caller may write to, and the groups the caller is in.</summary>
internal sealed record ChatDirectoryView(IReadOnlyList<ChatPerson> People, IReadOnlyList<MemberGroup> Groups);

/// <summary>A message as one member sees it.</summary>
/// <param name="AuthorName">Display name of the author, or of the account that acted for a notice, or null once their account is deleted.</param>
/// <param name="Mine">True for the messages the reader wrote.</param>
/// <param name="Kind"><c>text</c>, or for a notice <c>left</c>, <c>rejoined</c>, <c>removed</c> or <c>invited</c>.</param>
/// <param name="SubjectName">The account a notice of removal or invitation is about, or null.</param>
/// <param name="AboutMe">True when the reader is the account the notice is about.</param>
internal sealed record ChatMessageView(
    long Id, Guid ConversationId, string? AuthorName, string Text, DateTimeOffset SentAt, bool Mine, string Kind, string? SubjectName, bool AboutMe);

/// <summary>A conversation in the list of one member.</summary>
/// <param name="IsGroup">False for a conversation between two people, which members only hide.</param>
/// <param name="IsCreator">True when the reader started it, and may remove members.</param>
internal sealed record ConversationSummary(
    Guid Id, string? Title, IReadOnlyList<ChatPerson> Members, ChatMessageView? LastMessage, int Unread, bool IsGroup, bool IsCreator);

/// <summary>A group conversation the caller left and may come back to.</summary>
/// <param name="LeftAt">When the caller left, null only for a row written without it.</param>
internal sealed record LeftConversation(Guid Id, string? Title, IReadOnlyList<ChatPerson> Members, DateTimeOffset? LeftAt);

/// <summary>A page of messages, oldest first.</summary>
internal sealed record MessagePage(IReadOnlyList<ChatMessageView> Messages, bool HasMore);

/// <summary>Time the page waits before its next sign of life.</summary>
internal sealed record HeartbeatAnswer(int IntervalSeconds);

/// <summary>Whether the caller hides their presence from everyone.</summary>
internal sealed record PresencePreference(bool Hidden);
