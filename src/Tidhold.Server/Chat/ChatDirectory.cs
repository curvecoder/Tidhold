using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Groups;

namespace Tidhold.Server.Chat;

/// <summary>
/// The people an account may write to, as the administrator chose with <see cref="ChatOptions.Directory"/>. The same rule
/// decides whose presence it sees, so presence never reaches someone who could not write to that person (ADR 0038).
/// </summary>
internal sealed class ChatDirectory(TidholdDbContext database, ChatPresence presence, IOptions<ChatOptions> options)
{
    /// <summary>The people the caller may write to, with their presence, and the caller's groups.</summary>
    public async Task<ChatDirectoryView> ListAsync(Guid caller, CancellationToken cancellationToken)
    {
        var people = await PeopleOf(caller)
            .OrderBy(user => user.DisplayName)
            .Take(options.Value.MaximumListedPeople)
            .Select(user => new { user.Id, user.DisplayName, user.HidesPresence, user.IsServiceAccount })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var groups = await database.Groups.AsNoTracking()
            .Where(group => group.Members.Any(member => member.UserId == caller))
            .OrderBy(group => group.Name)
            .Select(group => new MemberGroup(group.Id, group.Name))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new ChatDirectoryView([.. people.Select(person => new ChatPerson(person.Id, person.DisplayName, presence.Of(person.Id, person.HidesPresence), person.IsServiceAccount))], groups);
    }

    /// <summary>
    /// The people the caller may choose from when sharing (ADR 0072): those of the discussions, without the accounts of programs.
    /// Where discussions are off, only people of a common group, whose names the caller could already see.
    /// </summary>
    public async Task<SharePeople> ListForSharingAsync(Guid caller, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var scope = limits.Enabled ? limits.Directory : ChatDirectoryScope.SharedGroups;
        var people = await PeopleOf(caller, scope)
            .Where(user => !user.IsServiceAccount)
            .OrderBy(user => user.DisplayName)
            .Take(limits.MaximumListedPeople + 1)
            .Select(user => new DirectoryUser(user.Id, user.DisplayName))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var groups = await database.Groups.AsNoTracking()
            .Where(group => group.Members.Any(member => member.UserId == caller))
            .OrderBy(group => group.Name)
            .Select(group => new DirectoryGroup(group.Id, group.Name))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var isComplete = scope == ChatDirectoryScope.Everyone && people.Count <= limits.MaximumListedPeople;
        return new SharePeople([.. people.Take(limits.MaximumListedPeople)], groups, isComplete);
    }

    /// <summary>Those of <paramref name="ids"/> the caller may write to.</summary>
    public async Task<HashSet<Guid>> ReachableAsync(Guid caller, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var reachable = await PeopleOf(caller).Where(user => ids.Contains(user.Id)).Select(user => user.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. reachable];
    }

    /// <summary>
    /// The accounts a conversation gains: the people named, who must all be in the caller's directory, and the active members
    /// of the caller's groups named, expanded now, with the set of those named one by one. A refusal names the first rule
    /// broken.
    /// </summary>
    public async Task<(List<Guid> People, HashSet<Guid> Named, IResult? Refusal)> ResolveAsync(
        Guid caller, IReadOnlyList<Guid>? userIds, IReadOnlyList<Guid>? groupIds, CancellationToken cancellationToken)
    {
        var limits = options.Value;
        var named = (userIds ?? []).Where(id => id != caller).Distinct().ToList();
        var groupsNamed = (groupIds ?? []).Distinct().ToList();

        // Checked before the database is asked, so that a long list costs nothing.
        if (named.Count + 1 > limits.MaximumMembers || groupsNamed.Count > limits.MaximumMembers)
        {
            return ([], [], Invalid("userIds", $"A conversation has at most {limits.MaximumMembers} people."));
        }

        var reachable = await ReachableAsync(caller, named, cancellationToken).ConfigureAwait(false);
        if (reachable.Count != named.Count)
        {
            return ([], [], Invalid("userIds", "Some of these people cannot be found."));
        }

        // As in the directory search, a group counts only for its members (ADR 0009).
        var groups = await database.Groups.AsNoTracking()
            .Where(group => groupsNamed.Contains(group.Id) && group.Members.Any(member => member.UserId == caller))
            .Select(group => group.Members.Select(member => member.UserId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (groups.Count != groupsNamed.Count)
        {
            return ([], [], Invalid("groupIds", "Some of these groups cannot be found."));
        }

        var fromGroups = groups.SelectMany(ids => ids).Where(id => id != caller).Distinct().ToList();
        var activeFromGroups = await database.Users.AsNoTracking()
            .Where(user => fromGroups.Contains(user.Id) && !user.IsDisabled)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var people = reachable.Concat(activeFromGroups).Distinct().ToList();
        return people.Count == 0 ? ([], [], Invalid("userIds", "Choose at least one other person.")) : (people, reachable, null);
    }

    /// <summary>Whether the account belongs to a program. It writes only where a person brought it (ADR 0041).</summary>
    public Task<bool> IsServiceAccountAsync(Guid caller, CancellationToken cancellationToken) =>
        database.Users.AnyAsync(user => user.Id == caller && user.IsServiceAccount, cancellationToken);

    public static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });

    // Disabled accounts never appear, and deleted ones no longer exist. A group shared with the caller is one both are
    // members of, whatever the group's name.
    private IQueryable<TidholdUser> PeopleOf(Guid caller) => PeopleOf(caller, options.Value.Directory);

    private IQueryable<TidholdUser> PeopleOf(Guid caller, ChatDirectoryScope scope)
    {
        var active = database.Users.AsNoTracking().Where(user => user.Id != caller && !user.IsDisabled);
        if (scope == ChatDirectoryScope.Everyone)
        {
            return active;
        }

        // A service account is in no group. Everyone may add it to a conversation, so that a family can bring Home Assistant
        // into its own (ADR 0041).
        var callerGroups = database.GroupMembers.Where(member => member.UserId == caller).Select(member => member.GroupId);
        return active.Where(user => user.IsServiceAccount || database.GroupMembers.Any(member => member.UserId == user.Id && callerGroups.Contains(member.GroupId)));
    }
}
