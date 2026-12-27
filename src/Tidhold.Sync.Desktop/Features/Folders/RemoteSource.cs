using Tidhold.Sync.Desktop.Texts;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Desktop.Features.Folders;

/// <summary>Where the files of a link may be in Tidhold: among the user's own, or in what someone shares with them (ADR 0067).</summary>
/// <param name="Label">What the user reads.</param>
/// <param name="Share">The share, or null for the user's own files.</param>
public sealed record RemoteSource(string Label, RemoteShare? Share)
{
    /// <summary>The user's own files.</summary>
    public static RemoteSource Own => new(UserText.Of("folders.ownFiles"), Share: null);

    /// <summary>What someone shares.</summary>
    public static RemoteSource Of(RemoteShare share) => new(share.IsReadOnly ? UserText.Of("folders.sourceReadOnly", share.Label) : share.Label, share);
}
