namespace Tidhold.Server.Blocking;

/// <summary>
/// Decides when the security log tells that automatic bans reached Tidhold:AutoBan:MaximumEntries (ADR 0039): once each time
/// the limit is reached, not at every lockout that finds it full. Used by the single ban worker only, so it needs no lock.
/// </summary>
internal sealed class AutomaticBanLimit
{
    private bool _reported;

    /// <summary>Takes the outcome of a ban.</summary>
    /// <param name="outcome">What became of the ban.</param>
    /// <returns>True when the limit must be reported now.</returns>
    public bool Reached(BanOutcome outcome)
    {
        if (outcome == BanOutcome.Banned)
        {
            _reported = false;
        }

        if (outcome != BanOutcome.QuotaReached || _reported)
        {
            return false;
        }

        _reported = true;
        return true;
    }
}
