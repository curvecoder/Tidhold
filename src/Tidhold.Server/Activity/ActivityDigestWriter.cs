using System.Globalization;
using Tidhold.Server.Access;
using Tidhold.Server.Localization;

namespace Tidhold.Server.Activity;

/// <summary>A digest as it is sent: a title and one line per entry, in the recipient's language.</summary>
internal sealed record ActivityDigest(string Title, string Body);

/// <summary>
/// Writes the digests. The sentences are written in English and put in the recipient's language through the <c>server.</c>
/// keys of the interface's translation files, as the alerts are (ADR 0031).
/// </summary>
internal sealed class ActivityDigestWriter(ServerTexts texts)
{
    public ActivityDigest Write(IReadOnlyList<ActivityEntry> entries, int total, string? language)
    {
        var tag = language ?? ServerTexts.Fallback;
        var lines = entries.Select(entry => texts.Translate(SentenceOf(entry), tag)).ToList();
        if (total > entries.Count)
        {
            lines.Add(texts.Translate(string.Create(CultureInfo.InvariantCulture, $"{total - entries.Count} more in Tidhold."), tag));
        }

        return new ActivityDigest(texts.Translate("New activity in Tidhold", tag), string.Join('\n', lines));
    }

    /// <summary>The English sentence of an entry. Each form matches a <c>server.activity-</c> template of the English file.</summary>
    public static string SentenceOf(ActivityEntry entry) => entry.ShareEnd is ShareEnd.None ? SentenceOfKind(entry) : SentenceOfEnd(entry);

    private static string SentenceOfEnd(ActivityEntry entry) => entry.ShareEnd switch
    {
        ShareEnd.ForYou => $"{entry.Actor} stopped sharing {entry.Target} with you.",
        ShareEnd.Owned => $"{entry.Actor} ended the share of {entry.Target}.",
        ShareEnd.PersonRemoved => $"{entry.Actor} removed {entry.Person} from the share of {entry.Target}.",
        ShareEnd.DeletedForYou when entry.Actor is null => $"{entry.Target}, which was shared with you, no longer exists.",
        ShareEnd.DeletedForYou => $"{entry.Actor} deleted {entry.Target}, which was shared with you.",
        ShareEnd.DeletedOwned when entry.Actor is null => $"{entry.Target}, which you shared, no longer exists.",
        ShareEnd.DeletedOwned => $"{entry.Actor} deleted {entry.Target}, which you shared.",
        _ => throw new ArgumentOutOfRangeException(nameof(entry), entry.ShareEnd, "An end of a share without a sentence."),
    };

    private static string SentenceOfKind(ActivityEntry entry) => entry.Kind switch
    {
        ActivityKind.FilesAdded when entry is { WasRefused: true, Actor: null } => $"A device or program of your account tried to change the protected folder {entry.Target}.",
        ActivityKind.FilesAdded when entry.WasRefused => $"{entry.Actor} tried to change the protected folder {entry.Target}.",
        ActivityKind.Shared => $"{entry.Actor} shared {entry.Target} with you.",
        ActivityKind.FilesAdded when entry.TargetIsFile => $"{entry.Actor} changed {entry.Target}.",
        ActivityKind.FilesAdded when entry.Count == 1 => $"{entry.Actor} added a file to {entry.Target}.",
        ActivityKind.FilesAdded => string.Create(CultureInfo.InvariantCulture, $"{entry.Actor} added {entry.Count} files to {entry.Target}."),
        ActivityKind.DropReceived when entry.Count == 1 => $"A file was received through the link to {entry.Target}.",
        ActivityKind.DropReceived => string.Create(CultureInfo.InvariantCulture, $"{entry.Count} files were received through the link to {entry.Target}."),
        ActivityKind.LinkExpiring => $"The link to {entry.Target} expires soon.",
        ActivityKind.SettingChanged => $"{entry.Actor} changed the setting {entry.Target}.",
        ActivityKind.AllowedNetworksChanged when string.Equals(entry.Target, AllowedNetworkListName.Administration, StringComparison.Ordinal) =>
            $"{entry.Actor} changed the networks allowed to reach administration.",
        ActivityKind.AllowedNetworksChanged => $"{entry.Actor} changed the networks allowed to reach the signed-in area.",
        ActivityKind.AddressBanned => $"The network {entry.Target} was banned after repeated sign-in lockouts.",
        ActivityKind.LockdownStarted => "The server was put in lockdown. Only administrators can sign in.",
        ActivityKind.LockdownLifted => $"{entry.Actor} lifted the lockdown.",
        ActivityKind.AdministratorRecovered => $"The administrator account {entry.Target} was taken back with a recovery link.",
        _ => throw new ArgumentOutOfRangeException(nameof(entry), entry.Kind, "An activity kind without a sentence."),
    };
}
