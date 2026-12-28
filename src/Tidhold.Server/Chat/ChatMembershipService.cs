using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Chat;

/// <summary>
/// Who is in a group conversation: members leave and come back, the creator removes someone, and every member invites
/// people or groups (ADR 0038). Every change posts a notice the others see. A conversation the caller is not an active
/// member of answers 404, as it does for reading it, so that nothing tells which conversations exist.
/// </summary>
internal sealed class ChatMembershipService(
    TidholdDbContext database, ChatService chat, ChatDirectory directory, ChatMessageWriter writer, IOptions<ChatOptions> options, TimeProvider time)
{
    /// <summary>The group conversations the caller left and may come back to, the latest left first.</summary>
    public async Task<List<LeftConversation>> LeftAsync(Guid caller, CancellationToken cancellationToken)
    {
        var rows = await database.ConversationMembers.AsNoTracking()
            .Where(member => member.UserId == caller && member.State == ConversationMemberState.Left)
            .Join(database.Conversations, member => member.ConversationId, conversation => conversation.Id, (member, conversation) => new { member.LeftAt, conversation.Id, conversation.Title })
            .OrderByDescending(row => row.LeftAt)
            .Take(options.Value.MaximumListedConversations)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Those who left see who is still there, without their presence: they are no longer in the conversation.
        var members = await chat.MembersAsync(caller, [.. rows.Select(row => row.Id)], cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row => new LeftConversation(row.Id, row.Title, [.. members[row.Id].Select(member => member with { Presence = null })], row.LeftAt))];
    }

    public Task<IResult> LeaveAsync(Guid caller, Guid conversationId, CancellationToken cancellationToken) =>
        ChangeAsync(conversationId, ConversationMemberState.Active, caller, async conversation =>
        {
            if (conversation.DirectKey is not null)
            {
                return Refused(TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Only a group conversation can be left. Hide this one instead."));
            }

            var member = conversation.Members.First(entry => entry.UserId == caller);
            member.State = ConversationMemberState.Left;
            member.LeftAt = time.GetUtcNow();
            return Done(TypedResults.NoContent(), await writer.SaveAsync(conversation, caller, ChatMessageKind.Left, string.Empty, subjectId: null, cancellationToken).ConfigureAwait(false));
        }, cancellationToken);

    public async Task<IResult> RejoinAsync(Guid caller, Guid conversationId, CancellationToken cancellationToken)
    {
        var result = await ChangeAsync(conversationId, ConversationMemberState.Left, caller, async conversation =>
        {
            // The rule of the directory may have changed since the person left. Coming back is open to whom a member could
            // still invite, and answers like an unknown conversation otherwise.
            var others = conversation.Members.Where(entry => entry.State == ConversationMemberState.Active).Select(entry => entry.UserId).ToList();
            if (others.Count > 0 && (await directory.ReachableAsync(caller, others, cancellationToken).ConfigureAwait(false)).Count == 0)
            {
                return Refused(TypedResults.NotFound());
            }

            if (IsFull(conversation, joining: 1))
            {
                return Refused(Full());
            }

            var member = conversation.Members.First(entry => entry.UserId == caller);
            member.State = ConversationMemberState.Active;
            member.LeftAt = null;
            return Done(TypedResults.NoContent(), await writer.SaveAsync(conversation, caller, ChatMessageKind.Rejoined, string.Empty, subjectId: null, cancellationToken).ConfigureAwait(false));
        }, cancellationToken).ConfigureAwait(false);
        return result is NoContent ? TypedResults.Ok(await chat.SummaryAsync(caller, conversationId, cancellationToken).ConfigureAwait(false)) : result;
    }

    /// <summary>Removes a member, or someone who left, for good: only the creator's invitation brings them back.</summary>
    public Task<IResult> RemoveAsync(Guid caller, Guid conversationId, Guid userId, CancellationToken cancellationToken) =>
        ChangeAsync(conversationId, ConversationMemberState.Active, caller, async conversation =>
        {
            // Between two people, either one hides the conversation. Removing the other would leave them unable to write back.
            if (conversation.DirectKey is not null)
            {
                return Refused(TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Nobody can be removed from a conversation between two people. Hide it instead."));
            }

            // The right stays with the creator. While the creator is out of the conversation, nobody holds it.
            if (conversation.CreatorId != caller)
            {
                return Refused(TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Only the person who started this conversation can remove someone."));
            }

            if (userId == caller)
            {
                return Refused(TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Leave the conversation instead of removing yourself."));
            }

            if (conversation.Members.Find(entry => entry.UserId == userId && entry.State != ConversationMemberState.Removed) is not { } member)
            {
                return Refused(TypedResults.NotFound());
            }

            member.State = ConversationMemberState.Removed;
            member.LeftAt = time.GetUtcNow();
            return Done(TypedResults.NoContent(), await writer.SaveAsync(conversation, caller, ChatMessageKind.Removed, string.Empty, userId, cancellationToken).ConfigureAwait(false));
        }, cancellationToken);

    /// <summary>
    /// Brings people into a group conversation: those named, from the caller's directory, and the members of the caller's
    /// groups named. Someone who left comes back. Someone the creator removed comes back only when the creator names them,
    /// and a group never brings them back. Those already in are left as they are.
    /// </summary>
    public async Task<IResult> InviteAsync(Guid caller, Guid conversationId, InviteRequest request, CancellationToken cancellationToken)
    {
        var result = await ChangeAsync(conversationId, ConversationMemberState.Active, caller, async conversation =>
        {
            if (conversation.DirectKey is not null)
            {
                return Refused(TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "People can be invited only to a group conversation. Start a new one with everyone instead."));
            }

            var (people, named, refusal) = await directory.ResolveAsync(caller, request.UserIds, request.GroupIds, cancellationToken).ConfigureAwait(false);
            if (refusal is not null)
            {
                return Refused(refusal);
            }

            var removed = conversation.Members.Where(entry => entry.State == ConversationMemberState.Removed).Select(entry => entry.UserId).ToHashSet();
            if (conversation.CreatorId != caller && named.Overlaps(removed))
            {
                return Refused(TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Only the person who started this conversation can invite back someone who was removed."));
            }

            var joining = people
                .Where(id => conversation.Members.Find(entry => entry.UserId == id) is not { State: ConversationMemberState.Active })
                .Where(id => named.Contains(id) || !removed.Contains(id))
                .ToList();
            if (IsFull(conversation, joining.Count))
            {
                return Refused(Full());
            }

            var notices = new List<ChatMessage>();
            foreach (var id in joining)
            {
                notices.Add(await JoinAsync(conversation, caller, id, cancellationToken).ConfigureAwait(false));
            }

            return Done(TypedResults.NoContent(), [.. notices]);
        }, cancellationToken).ConfigureAwait(false);
        return result is NoContent ? TypedResults.Ok(await chat.SummaryAsync(caller, conversationId, cancellationToken).ConfigureAwait(false)) : result;
    }

    // Each person invited gets a notice of their own, so that the others read who came and the person invited reads who asked.
    private Task<ChatMessage> JoinAsync(Conversation conversation, Guid caller, Guid userId, CancellationToken cancellationToken)
    {
        if (conversation.Members.Find(entry => entry.UserId == userId) is { } member)
        {
            member.State = ConversationMemberState.Active;
            member.LeftAt = null;
        }
        else
        {
            // The whole history is open to the person invited, as to one who comes back. Only what follows counts as unread.
            conversation.Members.Add(new ConversationMember { ConversationId = conversation.Id, UserId = userId, LastReadMessageId = conversation.LastMessageId });
        }

        return writer.SaveAsync(conversation, caller, ChatMessageKind.Invited, string.Empty, userId, cancellationToken);
    }

    /// <summary>
    /// Reads the conversation and changes it in one SQLite write transaction. Entity Framework opens it with
    /// <c>BEGIN IMMEDIATE</c>, which takes the write lock before anything is read: two changes at the same moment run one
    /// after the other, and the second sees what the first did. Without it, a removal could be undone by a rejoin that read
    /// the membership a moment before, and two invitations could pass the member limit together.
    /// </summary>
    private async Task<IResult> ChangeAsync(
        Guid conversationId, ConversationMemberState callerState, Guid caller, Func<Conversation, Task<MembershipChange>> change, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var conversation = await database.Conversations.Include(entity => entity.Members)
                .FirstOrDefaultAsync(
                    entity => entity.Id == conversationId && entity.Members.Any(member => member.UserId == caller && member.State == callerState),
                    cancellationToken)
                .ConfigureAwait(false);
            if (conversation is null)
            {
                return TypedResults.NotFound();
            }

            // A refusal leaves the transaction uncommitted, so whatever the change began is rolled back.
            var outcome = await change(conversation).ConfigureAwait(false);
            if (outcome.Result is not NoContent)
            {
                return outcome.Result;
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            foreach (var notice in outcome.Notices)
            {
                // Stored already, so the others hear of it even when the caller has gone.
                await writer.PublishAsync(conversation, notice, caller, CancellationToken.None).ConfigureAwait(false);
            }

            return outcome.Result;
        }
    }

    private static MembershipChange Refused(IResult result) => new(result, []);

    private static MembershipChange Done(IResult result, params ChatMessage[] notices) => new(result, notices);

    /// <summary>The answer to a change of membership, and the notices saved with it, published once committed.</summary>
    private sealed record MembershipChange(IResult Result, ChatMessage[] Notices);

    private bool IsFull(Conversation conversation, int joining) =>
        conversation.Members.Count(member => member.State == ConversationMemberState.Active) + joining > options.Value.MaximumMembers;

    private IResult Full() =>
        TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: $"A conversation has at most {options.Value.MaximumMembers} people.");
}
