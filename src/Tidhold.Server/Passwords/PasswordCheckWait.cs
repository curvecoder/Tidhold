namespace Tidhold.Server.Passwords;

/// <summary>
/// The time a password check may still wait before its hash is computed, counted from the moment the check began (ADR
/// 0043). The locks the check takes on the way, such as the one per account, spend from the same allowance as the wait for
/// a free computation. Otherwise a sign-in queued behind others at the same account would wait for each of them in turn,
/// and a burst would never be answered busy.
/// </summary>
internal sealed class PasswordCheckWait(TimeProvider clock, TimeSpan allowance)
{
    private readonly long _started = clock.GetTimestamp();

    /// <summary>What is left of the allowance, zero once it ran out: a free lock is still taken at once.</summary>
    public TimeSpan Remaining
    {
        get
        {
            var left = allowance - clock.GetElapsedTime(_started);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>The answer once the allowance ran out, which asks the client to come back after one whole allowance.</summary>
    public PasswordHashingBusyException Exceeded() =>
        // Retry-After is a whole number of seconds: the wait rounded up, so a client that retries at once does not just wait again.
        new(new TimeSpan(Math.Max(1, (long)Math.Ceiling(allowance.TotalSeconds)) * TimeSpan.TicksPerSecond));
}
