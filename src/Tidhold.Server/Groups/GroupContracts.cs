namespace Tidhold.Server.Groups;

internal sealed record GroupNameRequest(string Name);

internal sealed record GroupMemberSummary(Guid Id, string UserName, string DisplayName);

internal sealed record GroupSummary(Guid Id, string Name, IReadOnlyList<GroupMemberSummary> Members);

/// <summary>A group as its members see it.</summary>
internal sealed record MemberGroup(Guid Id, string Name);
