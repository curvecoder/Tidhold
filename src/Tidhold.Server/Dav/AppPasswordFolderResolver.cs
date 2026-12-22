using Tidhold.Server.Files;

namespace Tidhold.Server.Dav;

/// <summary>Checks the folder a new app password is limited to: a folder of the user's own home that exists (ADR 0044).</summary>
internal sealed class AppPasswordFolderResolver(FileAccessPolicy policy, FileNameRules rules)
{
    private const string NotAFolder = "Choose a folder of your files that exists.";

    /// <summary>
    /// The folder as a path from the home, null when none was asked (the whole home), or the sentence that says why it was refused.
    /// The home itself is the whole home, so it gives null too.
    /// </summary>
    public async Task<(string? Folder, string? Error)> ResolveAsync(Guid userId, string? requested, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requested))
        {
            return (null, null);
        }

        // The same reading as every path a client sends: no "..", no backslash, no empty or control segment.
        var (path, _) = RelativePath.Parse(requested.Trim(), rules);
        if (path is null)
        {
            return (null, NotAFolder);
        }

        if (path.IsRoot)
        {
            return (null, null);
        }

        if (path.Value.Length > AppPasswordConfiguration.StoredFolderMaximumLength)
        {
            return (null, NotAFolder);
        }

        var decision = await policy.AuthorizeAsync(userId, FileSpace.Home, path, SpaceAccess.Read, cancellationToken).ConfigureAwait(false);
        return decision.Grant is { } grant && Directory.Exists(grant.FullPath) ? (path.Value, null) : (null, NotAFolder);
    }
}
