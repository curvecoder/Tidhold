using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Chat;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>
/// Changes of membership that meet at the same moment (ADR 0038). Each test holds the database's write lock while the
/// changes start, so that they read the conversation before any of them can write, then lets them go. SQLite waits for
/// its lock without yielding the thread, so each change runs on a thread of its own.
/// </summary>
public sealed class ChatMembershipRaceTests
{
    // Long enough for the changes started under the lock to have read what they read before they wait for it.
    private static readonly TimeSpan HeldFor = TimeSpan.FromMilliseconds(500);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rejoin_WhenTheCreatorRemovesThePersonAtTheSameMoment_LeavesThemRemoved()
    {
        using var factory = new TidholdServerFactory();
        var (_, bob, conversation) = await GroupAsync(factory);
        await ChangeAsync(factory, service => service.LeaveAsync(bob, conversation, Token));

        int rejoined;
        using (var holder = factory.Services.CreateScope())
        {
            var database = holder.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var transaction = await database.Database.BeginTransactionAsync(Token);
            await using (transaction)
            {
                // The removal commits while the rejoin waits to write, as when the creator answers a moment earlier.
                await database.ConversationMembers.Where(member => member.ConversationId == conversation && member.UserId == bob)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(member => member.State, ConversationMemberState.Removed), Token);
                var rejoin = Task.Run(() => ChangeAsync(factory, service => service.RejoinAsync(bob, conversation, Token)), Token);
                await Task.Delay(HeldFor, Token);
                await transaction.CommitAsync(Token);
                rejoined = await rejoin;
            }
        }

        rejoined.Should().Be(StatusCodes.Status404NotFound);
        (await StateOfAsync(factory, conversation, bob)).Should().Be(ConversationMemberState.Removed);
    }

    [Fact]
    public async Task Invite_WhenTwoMembersInviteTheSamePersonAtTheSameMoment_AddsThemOnce()
    {
        using var factory = new TidholdServerFactory();
        var (ana, bob, conversation) = await GroupAsync(factory);
        var dan = await factory.CreateUserAsync("dan");
        var invite = new InviteRequest([dan], []);

        var statuses = await UnderLockAsync(factory,
            () => ChangeAsync(factory, service => service.InviteAsync(ana, conversation, invite, Token)),
            () => ChangeAsync(factory, service => service.InviteAsync(bob, conversation, invite, Token)));

        statuses.Should().AllBeEquivalentTo(StatusCodes.Status200OK);
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        (await database.ConversationMembers.CountAsync(member => member.ConversationId == conversation && member.UserId == dan, Token)).Should().Be(1);
        (await database.ChatMessages.CountAsync(message => message.ConversationId == conversation && message.SubjectId == dan, Token)).Should().Be(1);
    }

    [Fact]
    public async Task Invite_WhenTwoInvitationsTogetherWouldPassTheLimit_AcceptsOnlyOne()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Chat:MaximumMembers"] = "4" });
        var (ana, bob, conversation) = await GroupAsync(factory);
        var dan = await factory.CreateUserAsync("dan");
        var eve = await factory.CreateUserAsync("eve");

        var statuses = await UnderLockAsync(factory,
            () => ChangeAsync(factory, service => service.InviteAsync(ana, conversation, new InviteRequest([dan], []), Token)),
            () => ChangeAsync(factory, service => service.InviteAsync(bob, conversation, new InviteRequest([eve], []), Token)));

        statuses.Order().Should().Equal(StatusCodes.Status200OK, StatusCodes.Status400BadRequest);
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        (await database.ConversationMembers.CountAsync(member => member.ConversationId == conversation && member.State == ConversationMemberState.Active, Token))
            .Should().Be(4);
    }

    // Ana starts a group conversation with Bob and Cleo.
    private static async Task<(Guid Ana, Guid Bob, Guid Conversation)> GroupAsync(TidholdServerFactory factory)
    {
        var ana = await factory.CreateUserAsync("ana");
        var bob = await factory.CreateUserAsync("bob");
        var cleo = await factory.CreateUserAsync("cleo");
        using var scope = factory.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<ChatService>()
            .CreateAsync(ana, new CreateConversationRequest("Trip", [bob, cleo], []), Token);
        var summary = ((IValueHttpResult)created).Value.Should().BeOfType<ConversationSummary>().Subject;
        return (ana, bob, summary.Id);
    }

    // Each change runs in a scope of its own, as two requests do.
    private static async Task<int> ChangeAsync(TidholdServerFactory factory, Func<ChatMembershipService, Task<IResult>> change)
    {
        using var scope = factory.Services.CreateScope();
        var result = await change(scope.ServiceProvider.GetRequiredService<ChatMembershipService>());
        return ((IStatusCodeHttpResult)result).StatusCode ?? StatusCodes.Status200OK;
    }

    private static async Task<int[]> UnderLockAsync(TidholdServerFactory factory, params Func<Task<int>>[] changes)
    {
        using var holder = factory.Services.CreateScope();
        var database = holder.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var transaction = await database.Database.BeginTransactionAsync(Token);
        await using (transaction)
        {
            var running = changes.Select(change => Task.Run(change, Token)).ToArray();
            await Task.Delay(HeldFor, Token);
            await transaction.CommitAsync(Token);
            return await Task.WhenAll(running);
        }
    }

    private static async Task<ConversationMemberState> StateOfAsync(TidholdServerFactory factory, Guid conversation, Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().ConversationMembers
            .Where(member => member.ConversationId == conversation && member.UserId == userId)
            .Select(member => member.State)
            .SingleAsync(Token);
    }

    [Fact]
    public async Task Send_WhenTheAuthorIsRemovedAtTheSameMoment_SavesNothing()
    {
        using var factory = new TidholdServerFactory();
        var (_, bob, conversation) = await GroupAsync(factory);
        int sent;
        using (var holder = factory.Services.CreateScope())
        {
            var database = holder.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var transaction = await database.Database.BeginTransactionAsync(Token);
            await using (transaction)
            {
                await database.ConversationMembers.Where(member => member.ConversationId == conversation && member.UserId == bob)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(member => member.State, ConversationMemberState.Removed), Token);
                var sending = Task.Run(() => SendAsync(factory, bob, conversation), Token);
                await Task.Delay(HeldFor, Token);
                await transaction.CommitAsync(Token);
                sent = await sending;
            }
        }

        sent.Should().Be(StatusCodes.Status404NotFound);
    }

    private static async Task<int> SendAsync(TidholdServerFactory factory, Guid author, Guid conversation)
    {
        using var scope = factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ChatService>().SendAsync(author, conversation, new SendMessageRequest("hello"), Token);
        return ((IStatusCodeHttpResult)result).StatusCode ?? StatusCodes.Status200OK;
    }
}
