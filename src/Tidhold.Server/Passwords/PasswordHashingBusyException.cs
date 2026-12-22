namespace Tidhold.Server.Passwords;

/// <summary>
/// Every Argon2id computation was taken for longer than the wait allowed. The password was not checked, so the request is
/// neither a success nor a failure: it is answered 503 and counted nowhere (ADR 0043).
/// </summary>
public sealed class PasswordHashingBusyException(TimeSpan retryAfter) : Exception("Every password hash computation is taken.")
{
    /// <summary>How long the client is asked to wait before trying again.</summary>
    public TimeSpan RetryAfter { get; } = retryAfter;
}
