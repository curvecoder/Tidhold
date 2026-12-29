using Tidhold.Server.Settings;

namespace Tidhold.Server.Files;

/// <summary>Settings of the protected folders (ADR 0076).</summary>
[AppliesAtOnce]
internal sealed class ProtectedFoldersOptions
{
    public const string SectionName = "Tidhold:ProtectedFolders";

    public static readonly TimeSpan ShortestUnlock = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LongestUnlock = TimeSpan.FromDays(1);

    /// <summary>How long a folder stays unlocked once its owner typed the password again.</summary>
    public TimeSpan UnlockDuration { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Most protected folders of an account. They are all read for each file that is replaced or deleted.</summary>
    public int MaximumPerAccount { get; init; } = 100;
}
