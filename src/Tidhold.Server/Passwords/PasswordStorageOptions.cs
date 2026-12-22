using Tidhold.Server.Settings;

namespace Tidhold.Server.Passwords;

/// <summary>How account and link passwords are hashed and which ones are refused (section <c>Tidhold:Passwords</c>, ADR 0043).</summary>
[AppliesAtOnce]
internal sealed class PasswordStorageOptions
{
    public const string SectionName = "Tidhold:Passwords";

    /// <summary>Memory one Argon2id computation fills, in megabytes. The cost an attacker pays per guess grows with it.</summary>
    public int HashMemoryMegabytes { get; init; } = 19;

    /// <summary>Passes of Argon2id over that memory.</summary>
    public int HashIterations { get; init; } = 2;

    /// <summary>Argon2id computations that may run at once. Each one holds <see cref="HashMemoryMegabytes"/> while it runs.</summary>
    [ReadAtStart]
    public int MaximumConcurrentHashes { get; init; } = 2;

    /// <summary>How long a password check waits for a free computation before the server answers that it is busy.</summary>
    public TimeSpan MaximumHashWait { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often the count of accounts still on the former PBKDF2 hash is read again. While one remains, the answer to an
    /// unknown user name costs what such a check costs, so response times do not tell which accounts exist.
    /// </summary>
    public TimeSpan LegacyHashCheckInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Shortest time between two warnings that the server answered 503 because every computation stayed taken. The requests
    /// refused in between are counted in the next warning, so a flood of sign-ins does not fill the journal.
    /// </summary>
    public TimeSpan BusyWarningInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Whether a new password found in the list of leaked passwords shipped with Tidhold is refused.</summary>
    public bool RefuseLeakedPasswords { get; init; } = true;
}
