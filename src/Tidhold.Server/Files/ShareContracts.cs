namespace Tidhold.Server.Files;

/// <summary>A folder or a file of the caller's home to share.</summary>
internal sealed record ShareRequest(string? Path);

/// <summary>A right to give: <c>kind</c> is <c>user</c> or <c>group</c>, <c>right</c> is <c>read</c>, <c>write</c> or <c>manage</c>.</summary>
internal sealed record GrantRequest(string? Kind, Guid Id, string? Right);

/// <summary>The id of a share.</summary>
internal sealed record ShareCreated(Guid Id);

/// <summary>A right given on a share, with the name of whom it was given to.</summary>
internal sealed record GrantSummary(string Kind, Guid Id, string Name, string Right);

/// <summary>A share as its owner and its managers see it.</summary>
internal sealed record ShareSummary(Guid Id, Guid OwnerId, string Path, string Name, bool IsFile, IReadOnlyList<GrantSummary> Grants);

/// <summary>A share given to the caller.</summary>
internal sealed record IncomingShare(Guid Id, string Name, bool IsFile, string OwnerName, string Right);

/// <summary>An account found by a directory search. Its sign-in name stays private.</summary>
internal sealed record DirectoryUser(Guid Id, string DisplayName);

/// <summary>A group found by a directory search.</summary>
internal sealed record DirectoryGroup(Guid Id, string Name);

/// <summary>The people and groups to choose from when sharing. When the list is not complete, someone else is found by a search.</summary>
internal sealed record SharePeople(IReadOnlyList<DirectoryUser> Users, IReadOnlyList<DirectoryGroup> Groups, bool IsComplete);

/// <summary>What a directory search found.</summary>
internal sealed record DirectoryResult(IReadOnlyList<DirectoryUser> Users, IReadOnlyList<DirectoryGroup> Groups);
