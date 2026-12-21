namespace Tidhold.Server.Dav;

/// <summary>An app password to create.</summary>
/// <param name="Name">What the user calls it, such as the device it goes into.</param>
/// <param name="CurrentPassword">The account password, checked like a sign-in.</param>
internal sealed record CreateAppPasswordRequest(string Name, string CurrentPassword);

/// <summary>An app password as listed: never the password itself.</summary>
internal sealed record AppPasswordView(Guid Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

/// <summary>A new app password, with the password in clear for this one answer.</summary>
internal sealed record CreatedAppPassword(Guid Id, string Name, string Password, DateTimeOffset CreatedAt);
