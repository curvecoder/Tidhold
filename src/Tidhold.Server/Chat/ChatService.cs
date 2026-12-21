using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Chat;

/// <summary>Conversations and messages of the signed-in account. A conversation it is not in does not exist for it.</summary>
internal sealed class ChatService(TidholdDbContext database, ChatEvents events, IOptions<ChatOptions> options, TimeProvider time)
{
    public Task<List<ConversationSummary>> ListAsync(Guid caller, CancellationToken cancellationToken) =>
        SummariesAsync(caller, null, cancellationToken);

    public async Task<IResult> CreateAsync(Guid caller, CreateConversationRequest request, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        if (title?.Length > limits.TitleMaximumLength)
        {
            return Invalid("title", $"The name has at most {limits.TitleMaximumLength} characters.");
        }

        var (others, refusal) = await OtherMembersAsync(caller, request, cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (others.Count + 1 > limits.MaximumMembers)
        {
            return Invalid("userIds", $"A conversation has at most {limits.MaximumMembers} people.");
        }

        var direct = title is null && (request.GroupIds ?? []).Count == 0 && others.Count == 1 ? DirectKeyOf(caller, others[0]) : null;
        if (direct is not null && await ReopenDirectAsync(caller, direct, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return TypedResults.Ok(existing);
        }

        var conversation = new Conversation { Id = Guid.NewGuid(), Title = title, DirectKey = direct, CreatedAt = time.GetUtcNow() };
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
            return Invalid("text", $"A message has between 1 and {limits.MessageMaximumLength} characters.");
        }

        var conversation = await database.Conversations.Include(entity => entity.Members)
            .FirstOrDefaultAsync(entity => entity.Id == conversationId && entity.Members.Any(member => member.UserId == caller), cancellationToken)
            .ConfigureAwait(false);
        if (conversation is null)
        {
            return TypedResults.NotFound();
        }

        // The message id is known only once saved. The conversation and the author's reading point follow it in the same
        // transaction, so the list never orders by a message that does not exist.
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var message = new ChatMessage { ConversationId = conversationId, AuthorId = caller, Text = text, SentAt = time.GetUtcNow() };
            database.ChatMessages.Add(message);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            conversation.LastMessageId = message.Id;
            conversation.Members.First(member => member.UserId == caller).LastReadMessageId = message.Id;

            // A conversation someone hid comes back with the next message, as it would in any messaging application.
            conversation.Members.ForEach(member => member.IsHidden = false);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            var author = await database.Users.AsNoTracking().Where(user => user.Id == caller).Select(user => user.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            var view = new ChatMessageView(message.Id, conversationId, author, text, message.SentAt, Mine: true);
            events.Publish(conversation.Members.Select(member => member.UserId), view, caller);
            return TypedResults.Created($"/api/chat/conversations/{conversationId}/messages/{message.Id}", view);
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
                .Where(member => member.ConversationId == conversationId && member.UserId == caller)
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
                .Where(member => member.ConversationId == conversationId && member.UserId == caller)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(member => member.IsHidden, true).SetProperty(member => member.LastReadMessageId, id),
                    cancellationToken)
                .ConfigureAwait(false)
            : 0;
        return updated == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    // The other accounts a new conversation holds: the people named, and the active members of the caller's groups named.
    private async Task<(List<Guid> Others, IResult? Refusal)> OtherMembersAsync(Guid caller, CreateConversationRequest request, CancellationToken cancellationToken)
    {
        var userIds = (request.UserIds ?? []).Where(id => id != caller).Distinct().ToList();
        var groupIds = (request.GroupIds ?? []).Distinct().ToList();

        // Checked before the database is asked, so that a long list costs nothing.
        if (userIds.Count + 1 > options.Value.MaximumMembers || groupIds.Count > options.Value.MaximumMembers)
        {
            return ([], Invalid("userIds", $"A conversation has at most {options.Value.MaximumMembers} people."));
        }
        var activeUsers = await database.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && !user.IsDisabled)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (activeUsers.Count != userIds.Count)
        {
            return ([], Invalid("userIds", "Some of these people cannot be found."));
        }

        // As in the directory search, a group counts only for its members (ADR 0009).
        var groups = await database.Groups.AsNoTracking()
            .Where(group => groupIds.Contains(group.Id) && group.Members.Any(member => member.UserId == caller))
            .Select(group => group.Members.Select(member => member.UserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (groups.Count != groupIds.Count)
        {
            return ([], Invalid("groupIds", "Some of these groups cannot be found."));
        }

        var fromGroups = groups.SelectMany(ids => ids).Where(id => id != caller).Distinct().ToList();
        var activeFromGroups = await database.Users.AsNoTracking()
            .Where(user => fromGroups.Contains(user.Id) && !user.IsDisabled)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var others = activeUsers.Concat(activeFromGroups).Distinct().ToList();
        if (others.Count == 0)
        {
            return ([], Invalid("userIds", "Choose at least one other person."));
        }

        return (others, null);
    }

    private static string DirectKeyOf(Guid first, Guid second) =>
        first.CompareTo(second) < 0 ? $"{first:N}:{second:N}" : $"{second:N}:{first:N}";

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });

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
        database.ConversationMembers.AnyAsync(member => member.ConversationId == conversationId && member.UserId == caller, cancellationToken);

    private IQueryable<ChatMessageView> MessageViews(Guid caller, IQueryable<ChatMessage> messages) =>
        messages.Select(message => new ChatMessageView(
            message.Id,
            message.ConversationId,
            database.Users.Where(user => user.Id == message.AuthorId).Select(user => user.DisplayName).FirstOrDefault(),
            message.Text,
            message.SentAt,
            message.AuthorId == caller));

    private async Task<List<ConversationSummary>> SummariesAsync(Guid caller, Guid? only, CancellationToken cancellationToken)
    {
        var rows = await database.ConversationMembers.AsNoTracking()
            .Where(member => member.UserId == caller && (only == null ? !member.IsHidden : member.ConversationId == only))
            .Join(database.Conversations, member => member.ConversationId, conversation => conversation.Id, (member, conversation) => new { member, conversation })
            .OrderByDescending(row => row.conversation.LastMessageId)
            .ThenByDescending(row => row.conversation.CreatedAt)
            .Take(options.Value.MaximumListedConversations)
            .Select(row => new
            {
                row.conversation.Id,
                row.conversation.Title,
                row.conversation.LastMessageId,
                Members = database.ConversationMembers
                    .Where(other => other.ConversationId == row.conversation.Id && other.UserId != caller)
                    .Join(database.Users, other => other.UserId, user => user.Id, (other, user) => new ChatPerson(user.Id, user.DisplayName))
                    .ToList(),
                Unread = database.ChatMessages.Count(message =>
                    message.ConversationId == row.conversation.Id && message.Id > row.member.LastReadMessageId && message.AuthorId != caller),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var lastIds = rows.Select(row => row.LastMessageId).Where(id => id > 0).ToList();
        var lastMessages = await MessageViews(caller, database.ChatMessages.Where(message => lastIds.Contains(message.Id)))
            .ToDictionaryAsync(message => message.Id, cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => new ConversationSummary(
            row.Id,
            row.Title,
            [.. row.Members.OrderBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase)],
            lastMessages.GetValueOrDefault(row.LastMessageId),
            row.Unread))];
    }
}
