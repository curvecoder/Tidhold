using Tidhold.Server.Data;

namespace Tidhold.Server.Dav;

/// <summary>An app password to create.</summary>
/// <param name="Name">What the user calls it, such as the device it goes into.</param>
/// <param name="CurrentPassword">The account password, checked like a sign-in.</param>
/// <param name="Folder">The one folder of the home it opens, or nothing for the whole home and the shares (ADR 0044).</param>
/// <param name="Scope"><c>files</c>, the default, or <c>calendars</c> for the calendars and address books (ADR 0045).</param>
internal sealed record CreateAppPasswordRequest(string Name, string CurrentPassword, string? Folder = null, string? Scope = null);

/// <summary>An app password as listed: never the password itself.</summary>
/// <param name="Folder">The one folder it opens, or null when it opens the whole home and the shares.</param>
/// <param name="FolderDetached">Whether that folder was deleted or replaced since, so that the password opens nothing.</param>
/// <param name="Scope"><c>files</c> or <c>calendars</c>.</param>
internal sealed record AppPasswordView(Guid Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, string? Folder, bool FolderDetached, string Scope);

/// <summary>A new app password, with the password in clear for this one answer.</summary>
internal sealed record CreatedAppPassword(Guid Id, string Name, string Password, DateTimeOffset CreatedAt, string? Folder, string Scope);

/// <summary>
/// The account an app password opens, the one folder it is limited to when it is, whether that folder is gone, and whether
/// it opens files or calendars.
/// </summary>
internal sealed record VerifiedAppPassword(TidholdUser User, string? Folder, bool FolderDetached, AppPasswordScope Scope);
