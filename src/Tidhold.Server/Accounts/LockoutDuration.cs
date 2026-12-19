namespace Tidhold.Server.Accounts;

/// <summary>Lockout that doubles with each consecutive lockout, so persistent guessing costs exponentially more time.</summary>
internal static class LockoutDuration
{
    public static TimeSpan For(TimeSpan baseDuration, TimeSpan maximum, int consecutiveLockouts)
    {
        var duration = baseDuration;
        for (var lockout = 1; lockout < consecutiveLockouts; lockout++)
        {
            if (duration >= maximum / 2)
            {
                return maximum;
            }

            duration *= 2;
        }

        return duration < maximum ? duration : maximum;
    }
}
