namespace Tidhold.Server.Operations;

/// <summary>Something an administrator should know. <paramref name="Key"/> tells repeats of the same problem apart.</summary>
internal sealed record Alert(string Key, string Title, string Message);

/// <summary>Outcome of a send on one channel. <paramref name="Error"/> is null when it went through.</summary>
internal sealed record ChannelResult(string Channel, string? Error);
