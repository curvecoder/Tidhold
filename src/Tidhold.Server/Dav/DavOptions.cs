using Tidhold.Server.Settings;

namespace Tidhold.Server.Dav;

/// <summary>Settings of WebDAV access and app passwords (ADR 0027).</summary>
[AppliesAtOnce]
internal sealed class DavOptions
{
    public const string SectionName = "Tidhold:Dav";

    /// <summary>Whether <c>/dav/</c> is served: switched off, no route is mapped and app passwords cannot be created.</summary>
    [ReadAtStart]
    public bool Enabled { get; init; } = true;

    /// <summary>Most app passwords one account may hold.</summary>
    public int MaximumAppPasswords { get; init; } = 20;

    /// <summary>Most characters of the name of an app password.</summary>
    public int NameMaximumLength { get; init; } = 100;

    /// <summary>How often the last use of an app password is written, so that every request does not write the database.</summary>
    public TimeSpan LastUsedUpdateInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Most entries a folder listing returns; WebDAV has no paging, so a larger folder shows its first entries only.</summary>
    public int MaximumListingEntries { get; init; } = 10000;

    /// <summary>Lifetime of a lock: a client that holds one renews it before this ends, and an abandoned one ends with it (ADR 0029).</summary>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Name shown by the client when it asks for the user name and app password.</summary>
    public string Realm { get; init; } = "Tidhold";

    /// <summary>Locks one account may hold at once; a client that never releases its locks cannot fill the server's memory.</summary>
    public int MaximumLocksPerAccount { get; init; } = 1000;
}
