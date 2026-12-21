using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Chat;

/// <summary>
/// Saves a message or a notice in a conversation, with the changes of members already made on it, and hands it to the open
/// streams of the members.
/// </summary>
internal sealed class ChatMessageWriter(TidholdDbContext database, ChatEvents events, TimeProvider time)
{
    /// <summary>
    /// Saves the message in one transaction with the pending changes of <paramref name="conversation"/>, which must be
    /// tracked with its members, then hands it to the open streams.
    /// </summary>
    /// <param name="subjectId">The account a notice is about, which receives it even when it is no longer a member.</param>
    public async Task<ChatMessageView> PostAsync(
        Conversation conversation, Guid authorId, ChatMessageKind kind, string text, Guid? subjectId, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var message = await SaveAsync(conversation, authorId, kind, text, subjectId, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return await PublishAsync(conversation, message, authorId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Saves the message with the pending changes of <paramref name="conversation"/>, inside the transaction the caller
    /// opened. Nothing is published until <see cref="PublishAsync"/>, after the caller commits.
    /// </summary>
    public async Task<ChatMessage> SaveAsync(
        Conversation conversation, Guid authorId, ChatMessageKind kind, string text, Guid? subjectId, CancellationToken cancellationToken)
    {
        // The message id is known only once saved. The conversation and the author's reading point follow it in the same
        // transaction, so the list never orders by a message that does not exist.
        var message = new ChatMessage
        {
            ConversationId = conversation.Id,
            AuthorId = authorId,
            Text = text,
            SentAt = time.GetUtcNow(),
            Kind = kind,
            SubjectId = subjectId,
        };
        database.ChatMessages.Add(message);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        conversation.LastMessageId = message.Id;
        if (conversation.Members.Find(member => member.UserId == authorId) is { } author)
        {
            author.LastReadMessageId = message.Id;
        }

        // A conversation someone hid comes back with the next message, as it would in any messaging application.
        conversation.Members.ForEach(member => member.IsHidden = false);
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return message;
    }

    /// <summary>Hands a saved message to the open streams of the members, and returns it as its author reads it.</summary>
    public async Task<ChatMessageView> PublishAsync(Conversation conversation, ChatMessage message, Guid authorId, CancellationToken cancellationToken)
    {
        var subjectId = message.SubjectId;
        var names = await database.Users.AsNoTracking()
            .Where(user => user.Id == authorId || user.Id == subjectId)
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken)
            .ConfigureAwait(false);
        var view = new ChatMessageView(
            message.Id, conversation.Id, names.GetValueOrDefault(authorId), message.Text, message.SentAt, Mine: true, ChatMessageKindName.Of(message.Kind),
            subjectId is { } subject ? names.GetValueOrDefault(subject) : null, AboutMe: false);

        // The account that left or was removed still gets the notice, so that its other open pages drop the conversation.
        var readers = conversation.Members.Where(member => member.State == ConversationMemberState.Active).Select(member => member.UserId)
            .Append(authorId)
            .Concat(subjectId is { } about ? [about] : [])
            .Distinct();
        events.Publish(readers, view, authorId, subjectId);
        return view;
    }
}
