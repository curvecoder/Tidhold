using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Chat;

/// <summary>Conversations and messages of the signed-in account. A conversation it is not in does not exist for it.</summary>
internal sealed class ChatService(
    TidholdDbContext database, ChatDirectory directory, ChatMessageWriter writer, ChatPresence presence, IOptions<ChatOptions> options, TimeProvider time)
{
    public Task<List<ConversationSummary>> ListAsync(Guid caller, CancellationToken cancellationToken) =>
        SummariesAsync(caller, null, cancellationToken);

    /// <summary>The conversations the caller hid and in which nobody wrote since, so that the caller can show them again.</summary>
    public Task<List<ConversationSummary>> HiddenAsync(Guid caller, CancellationToken cancellationToken) =>
        SummariesAsync(caller, null, cancellationToken, hidden: true);

    public async Task<IResult> CreateAsync(Guid caller, CreateConversationRequest request, CancellationToken cancellationToken)
    {
        // A program writes only where a person brought it, so that a stolen service token cannot reach everyone (ADR 0041).
        if (await directory.IsServiceAccountAsync(caller, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "A service account cannot start a conversation.");
        }

        var limits = options.Value;
        var title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        if (title?.Length > limits.TitleMaximumLength)
        {
            return ChatDirectory.Invalid("title", $"The name has at most {limits.TitleMaximumLength} characters.");
        }

        var (others, _, refusal) = await directory.ResolveAsync(caller, request.UserIds, request.GroupIds, cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (others.Count + 1 > limits.MaximumMembers)
        {
            return ChatDirectory.Invalid("userIds", $"A conversation has at most {limits.MaximumMembers} people.");
        }

        var direct = title is null && (request.GroupIds ?? []).Count == 0 && others.Count == 1 ? DirectKeyOf(caller, others[0]) : null;
        if (direct is not null && await ReopenDirectAsync(caller, direct, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return TypedResults.Ok(existing);
        }

        var conversation = new Conversation { Id = Guid.NewGuid(), Title = title, DirectKey = direct, CreatorId = caller, CreatedAt = time.GetUtcNow() };
        conversation.Members.AddRange(others.Append(caller).Select(id => new ConversationMember { ConversationId = conversation.Id, UserId = id }));
        database.Conversations.Add(conversation);
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException) when (direct is not null)
        {
            // The other person started the same conversation at the same moment. The unique key kept one, which both open.
            database.ChangeTracker.Clear();
            return await ReopenDirectAsync(caller, direct, cancellationToken).ConfigureAwait(false) is { } raced
                ? TypedResults.Ok(raced)
                : TypedResults.Conflict();
        }
        var created = await SummariesAsync(caller, conversation.Id, cancellationToken).ConfigureAwait(false);
        return TypedResults.Created($"/api/chat/conversations/{conversation.Id}", created[0]);
    }

    public async Task<Results<Ok<MessagePage>, NotFound>> MessagesAsync(Guid caller, Guid conversationId, long? before, CancellationToken cancellationToken)
    {
        if (!await IsMemberAsync(caller, conversationId, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.NotFound();
        }

        var pageSize = options.Value.PageSize;
        var newestFirst = await MessageViews(caller, database.ChatMessages
                .Where(message => message.ConversationId == conversationId && (before == null || message.Id < before))
                .OrderByDescending(message => message.Id)
                .Take(pageSize + 1))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var page = newestFirst.Take(pageSize).Reverse().ToList();
        return TypedResults.Ok(new MessagePage(page, newestFirst.Count > pageSize));
    }

    public async Task<IResult> SendAsync(Guid caller, Guid conversationId, SendMessageRequest request, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var text = request.Text?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > limits.MessageMaximumLength)
        {
            return ChatDirectory.Invalid("text", $"A message has between 1 and {limits.MessageMaximumLength} characters.");
        }

        // The members are read under the write lock, as for a change of members: someone removed a moment earlier neither
        // writes nor receives anything more.
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var conversation = await database.Conversations.Include(entity => entity.Members)
                .FirstOrDefaultAsync(entity => entity.Id == conversationId && entity.Members.Any(member => member.UserId == caller && member.State == ConversationMemberState.Active), cancellationToken)
                .ConfigureAwait(false);
            if (conversation is null)
            {
                return TypedResults.NotFound();
            }

            var message = await writer.SaveAsync(conversation, caller, ChatMessageKind.Text, text, subjectId: null, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            // The message is stored: a sender who goes away now must not keep it from the others.
            var view = await writer.PublishAsync(conversation, message, caller, CancellationToken.None).ConfigureAwait(false);
            return TypedResults.Created($"/api/chat/conversations/{conversationId}/messages/{view.Id}", view);
        }
    }

    public async Task<Results<NoContent, NotFound>> MarkReadAsync(Guid caller, Guid conversationId, CancellationToken cancellationToken)
    {
        var last = await database.Conversations.AsNoTracking()
            .Where(conversation => conversation.Id == conversationId)
            .Select(conversation => (long?)conversation.LastMessageId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var updated = last is { } id
            ? await database.ConversationMembers
                .Where(member => member.ConversationId == conversationId && member.UserId == caller && member.State == ConversationMemberState.Active)
                .ExecuteUpdateAsync(setters => setters.SetProperty(member => member.LastReadMessageId, id), cancellationToken)
                .ConfigureAwait(false)
            : 0;
        return updated == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    /// <summary>Takes the conversation off the caller's list, read up to its last message, until a new message arrives.</summary>
    public async Task<Results<NoContent, NotFound>> HideAsync(Guid caller, Guid conversationId, CancellationToken cancellationToken)
    {
        var last = await database.Conversations.AsNoTracking()
            .Where(conversation => conversation.Id == conversationId)
            .Select(conversation => (long?)conversation.LastMessageId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var updated = last is { } id
            ? await database.ConversationMembers
                .Where(member => member.ConversationId == conversationId && member.UserId == caller && member.State == ConversationMemberState.Active)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(member => member.IsHidden, true).SetProperty(member => member.LastReadMessageId, id),
                    cancellationToken)
                .ConfigureAwait(false)
            : 0;
        return updated == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    /// <summary>Puts a hidden conversation back in the caller's list without waiting for its next message.</summary>
    public async Task<Results<NoContent, NotFound>> ShowAsync(Guid caller, Guid conversationId, CancellationToken cancellationToken)
    {
        var updated = await database.ConversationMembers
            .Where(member => member.ConversationId == conversationId && member.UserId == caller && member.State == ConversationMemberState.Active)
            .ExecuteUpdateAsync(setters => setters.SetProperty(member => member.IsHidden, false), cancellationToken)
            .ConfigureAwait(false);
        return updated == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    private static string DirectKeyOf(Guid first, Guid second) =>
        first.CompareTo(second) < 0 ? $"{first:N}:{second:N}" : $"{second:N}:{first:N}";

    // A conversation between two people is unique: asking for it again opens the same one, and shows it again to a member who
    // hid it.
    private async Task<ConversationSummary?> ReopenDirectAsync(Guid caller, string directKey, CancellationToken cancellationToken)
    {
        var conversation = await database.Conversations.Include(entity => entity.Members)
            .FirstOrDefaultAsync(entity => entity.DirectKey == directKey, cancellationToken)
            .ConfigureAwait(false);
        if (conversation is null)
        {
            return null;
        }

        var member = conversation.Members.Find(entry => entry.UserId == caller);
        if (member is null)
        {
            conversation.Members.Add(new ConversationMember { ConversationId = conversation.Id, UserId = caller, LastReadMessageId = conversation.LastMessageId });
        }
        else
        {
            member.IsHidden = false;
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return (await SummariesAsync(caller, conversation.Id, cancellationToken).ConfigureAwait(false))[0];
    }

    private Task<bool> IsMemberAsync(Guid caller, Guid conversationId, CancellationToken cancellationToken) =>
        database.ConversationMembers.AnyAsync(
            member => member.ConversationId == conversationId && member.UserId == caller && member.State == ConversationMemberState.Active, cancellationToken);

    private IQueryable<ChatMessageView> MessageViews(Guid caller, IQueryable<ChatMessage> messages) =>
        messages.Select(message => new ChatMessageView(
            message.Id,
            message.ConversationId,
            database.Users.Where(user => user.Id == message.AuthorId).Select(user => user.DisplayName).FirstOrDefault(),
            message.Text,
            message.SentAt,
            message.AuthorId == caller,
            ChatMessageKindName.Of(message.Kind),
            database.Users.Where(user => user.Id == message.SubjectId).Select(user => user.DisplayName).FirstOrDefault(),
            message.SubjectId == caller));

    /// <summary>The conversation <paramref name="conversationId"/> as the caller lists it, or null when the caller is not an active member.</summary>
    public async Task<ConversationSummary?> SummaryAsync(Guid caller, Guid conversationId, CancellationToken cancellationToken) =>
        (await SummariesAsync(caller, conversationId, cancellationToken).ConfigureAwait(false)).FirstOrDefault();

    /// <summary>The other active members of conversations, each with the presence the caller may see.</summary>
    public async Task<Dictionary<Guid, List<ChatPerson>>> MembersAsync(Guid caller, IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        var rows = await database.ConversationMembers.AsNoTracking()
            .Where(member => conversationIds.Contains(member.ConversationId) && member.UserId != caller && member.State == ConversationMemberState.Active)
            .Join(database.Users, member => member.UserId, user => user.Id, (member, user) => new { member.ConversationId, user.Id, user.DisplayName, user.HidesPresence, user.IsServiceAccount })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var reachable = await directory.ReachableAsync(caller, [.. rows.Select(row => row.Id).Distinct()], cancellationToken).ConfigureAwait(false);
        return conversationIds.ToDictionary(
            id => id,
            id => rows.Where(row => row.ConversationId == id)
                .Select(row => new ChatPerson(row.Id, row.DisplayName, reachable.Contains(row.Id) ? presence.Of(row.Id, row.HidesPresence) : null, row.IsServiceAccount))
                .OrderBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
    }

    private async Task<List<ConversationSummary>> SummariesAsync(Guid caller, Guid? only, CancellationToken cancellationToken, bool hidden = false)
    {
        var rows = await database.ConversationMembers.AsNoTracking()
            .Where(member => member.UserId == caller && member.State == ConversationMemberState.Active && (only == null ? member.IsHidden == hidden : member.ConversationId == only))
            .Join(database.Conversations, member => member.ConversationId, conversation => conversation.Id, (member, conversation) => new { member, conversation })
            .OrderByDescending(row => row.conversation.LastMessageId)
            .ThenByDescending(row => row.conversation.CreatedAt)
            .Take(options.Value.MaximumListedConversations)
            .Select(row => new
            {
                row.conversation.Id,
                row.conversation.Title,
                row.conversation.LastMessageId,
                IsGroup = row.conversation.DirectKey == null,
                IsCreator = row.conversation.CreatorId == caller,
                Unread = database.ChatMessages.Count(message =>
                    message.ConversationId == row.conversation.Id && message.Id > row.member.LastReadMessageId && message.AuthorId != caller),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var members = await MembersAsync(caller, [.. rows.Select(row => row.Id)], cancellationToken).ConfigureAwait(false);
        var lastIds = rows.Select(row => row.LastMessageId).Where(id => id > 0).ToList();
        var lastMessages = await MessageViews(caller, database.ChatMessages.Where(message => lastIds.Contains(message.Id)))
            .ToDictionaryAsync(message => message.Id, cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => new ConversationSummary(
            row.Id, row.Title, members[row.Id], lastMessages.GetValueOrDefault(row.LastMessageId), row.Unread, row.IsGroup, row.IsCreator))];
    }
}
