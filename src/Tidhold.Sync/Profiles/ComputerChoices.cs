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
internal sealed record ChoicesStep(ComputerChoices? Follow, IReadOnlyList<ComputerChoices> Offers)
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
            return new ChoicesStep(FindToFollow(own, others), []);
        }

        return new ChoicesStep(null, [.. others.Where(choices => choices.ChangedAt > own.ChoicesSeenAt).Select(choices => choices.Beyond(own.ExcludedFolders, own.Filters)).Where(choices => !choices.IsEmpty)]);
    }

    private static ComputerChoices? FindToFollow(SyncProfile own, List<ComputerChoices> others)
    {
        var latest = others.Where(choices => choices.IsCommon).MaxBy(choices => choices.ChangedAt);
        if (latest is null || latest.IsSameAs(own))
        {
            return null;
        }

        // Before it was one of them, what this computer left out was its own affair. Since then, its last change counts too.
        return own.Shared is not { IsCommon: true } shared || (shared.IsOf(own) && latest.ChangedAt > shared.ChangedAt) ? latest : null;
    }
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

    public bool IsOf(SyncProfile profile) => string.Equals(Digest, DigestOf(profile), StringComparison.Ordinal);

    private static string DigestOf(SyncProfile profile)
    {
        var lines = profile.ExcludedFolders.Select(path => $"path {path}").Concat(profile.Filters.Select(filter => $"{(filter.IsFolder ? "folders" : "files")} {filter.Pattern}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines.Select(line => line.ToUpperInvariant()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))));
    }
}
