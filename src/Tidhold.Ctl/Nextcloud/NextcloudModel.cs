namespace Tidhold.Ctl.Nextcloud;

/// <summary>A Nextcloud and the account tidholdctl signs in with.</summary>
/// <param name="Address">Where Nextcloud answers, ending with a slash.</param>
/// <param name="UserName">The name the account signs in with.</param>
/// <param name="Password">An app password of the account.</param>
internal sealed record NextcloudServer(Uri Address, string UserName, string Password)
{
    // The record prints its fields, and the password must never reach a log or the console.
    public override string ToString() => $"{UserName} on {Address}";
}

/// <summary>The account Nextcloud signed in.</summary>
/// <param name="Id">Its identifier, which names its folders in WebDAV.</param>
/// <param name="DisplayName">The name others see.</param>
/// <param name="Email">Its email address, or empty.</param>
internal sealed record NextcloudAccount(string Id, string DisplayName, string Email);

/// <summary>A calendar or an address book.</summary>
internal enum NextcloudCollectionKind
{
    Calendar,
    AddressBook,
}

/// <summary>A calendar or an address book the account owns.</summary>
/// <param name="Kind">Calendar or address book.</param>
/// <param name="Name">Its display name.</param>
/// <param name="Color">Its color, as <c>#RRGGBB</c> or <c>#RRGGBBAA</c>, or empty.</param>
/// <param name="Address">Its address in CalDAV or CardDAV.</param>
internal sealed record NextcloudCollectionInfo(NextcloudCollectionKind Kind, string Name, string Color, Uri Address);

/// <summary>A file or a folder of the account.</summary>
/// <param name="Name">Its name, decoded.</param>
/// <param name="IsFolder">Whether it is a folder.</param>
/// <param name="Length">Its size in bytes, zero for a folder.</param>
/// <param name="Modified">When it was last changed.</param>
/// <param name="IsShared">Whether another account shared it, or a mount such as a group folder holds it.</param>
internal sealed record NextcloudEntry(string Name, bool IsFolder, long Length, DateTimeOffset Modified, bool IsShared);

/// <summary>Nextcloud refused a call, or answered with something tidholdctl cannot read. The message says which and why.</summary>
public sealed class NextcloudException(string message) : Exception(message);
