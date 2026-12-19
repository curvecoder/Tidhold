namespace Tidhold.Server.Groups;

/// <summary>Limits of the groups an administrator creates.</summary>
internal sealed class GroupOptions
{
    public const string SectionName = "Tidhold:Groups";

    /// <summary>Longest group name; the database column holds up to 256 characters.</summary>
    public int NameMaximumLength { get; init; } = 64;
}
