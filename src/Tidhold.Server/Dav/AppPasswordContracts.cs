using Tidhold.Server.Data;

namespace Tidhold.Server.Dav;

/// <summary>An app password to create.</summary>
/// <param name="Name">What the user calls it, such as the device it goes into.</param>
/// <param name="CurrentPassword">The account password, checked like a sign-in.</param>
/// <param name="Folder">The one folder of the home it opens, or nothing for the whole home and the shares (ADR 0044).</param>
internal sealed record CreateAppPasswordRequest(string Name, string CurrentPassword, string? Folder = null);

/// <summary>An app password as listed: never the password itself.</summary>
/// <param name="Folder">The one folder it opens, or null when it opens the whole home and the shares.</param>
/// <param name="FolderDetached">Whether that folder was deleted or replaced since, so that the password opens nothing.</param>
internal sealed record AppPasswordView(Guid Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, string? Folder, bool FolderDetached);

/// <summary>A new app password, with the password in clear for this one answer.</summary>
internal sealed record CreatedAppPassword(Guid Id, string Name, string Password, DateTimeOffset CreatedAt, string? Folder);

/// <summary>The account an app password opens, the one folder it is limited to when it is, and whether that folder is gone.</summary>
internal sealed record VerifiedAppPassword(TidholdUser User, string? Folder, bool FolderDetached);
