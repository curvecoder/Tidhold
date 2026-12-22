namespace Tidhold.Server.Emergency;

/// <summary>Whether the server is in lockdown, since when and who started it (ADR 0040).</summary>
internal sealed record LockdownView(bool Active, DateTimeOffset? StartedAt, string? StartedBy);

/// <summary>Who lifts the lockdown, for the security log and the activity of the other administrators.</summary>
/// <param name="By">User name of the administrator, or tidholdctl.</param>
/// <param name="ActorId">The administrator's account, or null for tidholdctl.</param>
/// <param name="ClientAddress">Address of the administrator as seen after the trusted proxies, or null for tidholdctl.</param>
/// <param name="Path">Request path, or tidholdctl.</param>
internal sealed record LockdownAuthor(string By, Guid? ActorId, System.Net.IPAddress? ClientAddress, string Path);
