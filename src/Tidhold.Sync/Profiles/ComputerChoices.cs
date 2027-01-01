using System.Security.Cryptography;
using System.Text;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Profiles;

/// <summary>What one computer of the account leaves out of a folder of Tidhold (ADR 0080).</summary>
/// <param name="Id">Link of that computer.</param>
/// <param name="Computer">Its name.</param>
/// <param name="IsCommon">Whether it keeps the same exclusions as the other computers that say so.</param>
/// <param name="ChangedAt">When it last left out something else, by the clock of the server.</param>
/// <param name="Excluded">Paths from the folder.</param>
/// <param name="Filters">Patterns.</param>
internal sealed record ComputerChoices(Guid Id, string Computer, bool IsCommon, DateTimeOffset ChangedAt, IReadOnlyList<string> Excluded, IReadOnlyList<ExclusionFilter> Filters)
{
    /// <summary>When the computer last told them, or null when the server does not say.</summary>
    public DateTimeOffset? SeenAt { get; init; }

    public bool IsEmpty => Excluded.Count + Filters.Count == 0;

    /// <summary>Whether a link leaves out the same, in any order.</summary>
    public bool IsSameAs(SyncProfile profile) =>
        Excluded.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(profile.ExcludedFolders) && Filters.ToHashSet().SetEquals(profile.Filters);

    /// <summary>The part a link does not leave out yet.</summary>
    public ComputerChoices Beyond(IReadOnlyCollection<string> excluded, IReadOnlyCollection<ExclusionFilter> filters)
    {
        List<string> known = [.. excluded];
        return this with { Excluded = [.. Excluded.Where(path => !SyncFolder.IsLeftOut(known, path))], Filters = [.. Filters.Except(filters)] };
    }
}

/// <summary>What a link does with the choices of the other computers.</summary>
/// <param name="Follow">Choices to take instead of its own, or null.</param>
/// <param name="Offers">Choices to tell the user of, without what the link has already.</param>
/// <param name="IsJoining">Whether the choices to take hold those of the link too, which the others do not have yet.</param>
internal sealed record ChoicesStep(ComputerChoices? Follow, IReadOnlyList<ComputerChoices> Offers, bool IsJoining = false)
{
    public static readonly ChoicesStep None = new(null, []);

    /// <summary>Decides, once the server told what each computer leaves out.</summary>
    /// <param name="own">The link.</param>
    /// <param name="known">The choices of all the computers, this one included.</param>
    public static ChoicesStep Of(SyncProfile own, IReadOnlyList<ComputerChoices> known)
    {
        // Files followed alone leave nothing out.
        if (own.Files.Count > 0)
        {
            return None;
        }

        var others = known.Where(choices => choices.Id != own.ChoicesId).ToList();
        if (own.HasSameChoices)
        {
            return FindToFollow(own, others);
        }

        return new ChoicesStep(null, [.. others.Where(choices => choices.ChangedAt > own.ChoicesSeenAt).Select(choices => choices.Beyond(own.ExcludedFolders, own.Filters)).Where(choices => !choices.IsEmpty)]);
    }

    private static ChoicesStep FindToFollow(SyncProfile own, List<ComputerChoices> others)
    {
        if (others.Where(choices => choices.IsCommon).MaxBy(choices => choices.ChangedAt) is not { } latest || latest.IsSameAs(own))
        {
            return None;
        }

        if (own.Shared is { IsCommon: true } shared)
        {
            // What the user changed here since is told first.
            return shared.IsOf(own) && latest.ChangedAt > shared.ChangedAt ? new ChoicesStep(latest, []) : None;
        }

        // It was not one of them until now. Without its own list, files it left out would come back without a question.
        var both = latest with { Excluded = FolderPair.Merge(own.ExcludedFolders, latest.Excluded, []), Filters = [.. own.Filters.Union(latest.Filters)] };
        return both.IsSameAs(own) ? None : new ChoicesStep(both, [], IsJoining: true);
    }
}

/// <summary>What the user decided about the exclusions of the other computers.</summary>
/// <param name="SeenAt">The last change the user looked at.</param>
/// <param name="HasSame">Whether the link leaves out the same as they do, or null to leave that as it is.</param>
internal sealed record ChoicesDecision(DateTimeOffset SeenAt, bool? HasSame)
{
    public SyncProfile Apply(SyncProfile profile) =>
        profile with { ChoicesSeenAt = SeenAt > profile.ChoicesSeenAt ? SeenAt : profile.ChoicesSeenAt, HasSameChoices = HasSame ?? profile.HasSameChoices };
}

/// <summary>
/// The exclusions a link last had in common with the server: those it told, or those it took from another computer. What
/// differs from them since was changed here.
/// </summary>
/// <param name="Digest">Digest of the exclusions.</param>
/// <param name="ChangedAt">When they were changed, on whatever computer, by the clock of the server.</param>
/// <param name="IsCommon">Whether the link kept the same as the others then.</param>
internal sealed record SharedChoices(string Digest, DateTimeOffset ChangedAt, bool IsCommon)
{
    public static SharedChoices Of(SyncProfile profile, DateTimeOffset changedAt) => new(DigestOf(profile), changedAt, profile.HasSameChoices);

    /// <summary>Whether a link is still as it was: about the same folder, with the same exclusions and the same decision.</summary>
    public static bool IsUnchanged(SyncProfile before, SyncProfile now) =>
        now.HasFolder && now.ChoicesId == before.ChoicesId && now.Share == before.Share && now.HasSameChoices == before.HasSameChoices
        && string.Equals(now.RemoteFolder, before.RemoteFolder, StringComparison.Ordinal) && string.Equals(DigestOf(now), DigestOf(before), StringComparison.Ordinal);

    public bool IsOf(SyncProfile profile) => string.Equals(Digest, DigestOf(profile), StringComparison.Ordinal);

    private static string DigestOf(SyncProfile profile)
    {
        var lines = profile.ExcludedFolders.Select(path => $"path {path}").Concat(profile.Filters.Select(filter => $"{(filter.IsFolder ? "folders" : "files")} {filter.Pattern}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines.Select(line => line.ToUpperInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))));
    }
}
