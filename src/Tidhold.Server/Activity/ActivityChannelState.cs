using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Activity;

/// <summary>How one channel fared with one account: today's sends, for the daily limits, and the failures in a row.</summary>
internal sealed class ActivityChannelState
{
    public Guid UserId { get; set; }

    /// <summary><see cref="IDigestChannel.Name"/> of the channel.</summary>
    public string Channel { get; set; } = string.Empty;

    /// <summary>Day (UTC) the counts below are for.</summary>
    public DateOnly Day { get; set; }

    public int DigestsSent { get; set; }

    public int ConfirmationsSent { get; set; }

    /// <summary>Failed sends since the last one that went through, whatever the day.</summary>
    public int FailedAttempts { get; set; }
}

/// <summary>Reads the state of a channel for today.</summary>
internal static class ActivityChannelStateQueries
{
    /// <summary>The tracked state of <paramref name="channel"/> for the account, added when missing and with today's counts.</summary>
    public static async Task<ActivityChannelState> TodayAsync(this TidholdDbContext database, Guid userId, string channel, DateOnly today, CancellationToken cancellationToken)
    {
        var state = await database.ActivityChannelStates.FindAsync([userId, channel], cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            state = new ActivityChannelState { UserId = userId, Channel = channel, Day = today };
            database.ActivityChannelStates.Add(state);
        }

        if (state.Day != today)
        {
            state.Day = today;
            state.DigestsSent = 0;
            state.ConfirmationsSent = 0;
        }

        return state;
    }

    /// <summary>The UTC day of <paramref name="now"/>.</summary>
    public static DateOnly DayOf(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);
}
