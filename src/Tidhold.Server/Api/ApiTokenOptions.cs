using Tidhold.Server.Settings;

namespace Tidhold.Server.Api;

/// <summary>Settings of the API tokens (section <c>Tidhold:ApiTokens</c>, ADR 0041).</summary>
[AppliesAtOnce]
internal sealed class ApiTokenOptions
{
    public const string SectionName = "Tidhold:ApiTokens";

    /// <summary>Most tokens one account may hold.</summary>
    public int MaximumPerAccount { get; init; } = 20;

    /// <summary>Longest lifetime, in days, a token may be given. Every token has an end.</summary>
    public int MaximumLifetimeDays { get; init; } = 365;

    /// <summary>Most characters of the name of a token.</summary>
    public int NameMaximumLength { get; init; } = 100;

    /// <summary>Most networks one token may be limited to.</summary>
    public int MaximumNetworks { get; init; } = 20;

    /// <summary>How often the last use of a token is written, so that every request does not write the database.</summary>
    public TimeSpan LastUsedUpdateInterval { get; init; } = TimeSpan.FromMinutes(5);
}
