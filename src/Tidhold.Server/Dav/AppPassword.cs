namespace Tidhold.Server.Dav;

/// <summary>A password that opens the files of one account over WebDAV, and nothing else (ADR 0027).</summary>
internal sealed class AppPassword
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Name the user gave, such as the device it is typed into.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>SHA-256 of the password in its normal form. The password itself is shown once and never stored.</summary>
    public byte[] SecretHash { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Last request it opened, written at most once per <c>LastUsedUpdateInterval</c>.</summary>
    public DateTimeOffset? LastUsedAt { get; set; }

    /// <summary>
    /// The one folder of the home it opens, as a path from the home, which WebDAV then shows as its top folder. Null opens the
    /// whole home and the shares (ADR 0044).
    /// </summary>
    public string? Folder { get; set; }

    /// <summary>
    /// Whether the folder was deleted, or replaced by another entry, after the password was made. A detached password opens
    /// nothing, even when a folder of the same name appears again, so that it never reaches content it was not given (ADR 0044).
    /// </summary>
    public bool FolderDetached { get; set; }

    /// <summary>What it opens: the files, or the calendars and address books (ADR 0045). Never both.</summary>
    public AppPasswordScope Scope { get; set; }
}

/// <summary>What an app password opens. A device that syncs calendars has no need to reach the files, and the other way round.</summary>
internal enum AppPasswordScope
{
    Files = 0,
    Calendars = 1,
}
