namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>Which credentials a request carries. The real ones are added at sending time only, so a request never holds a secret.</summary>
internal enum DavCredential
{
    /// <summary>The app password that opens the files.</summary>
    Files,

    /// <summary>The app password that opens the calendars and address books.</summary>
    Calendars,

    /// <summary>A malformed or wrong <c>Authorization</c> value, held in <see cref="DavRequest.BrokenAuthorization"/>.</summary>
    Broken,

    /// <summary>No <c>Authorization</c> header.</summary>
    None,
}

/// <summary>One header of a generated request.</summary>
internal sealed record DavHeader(string Name, string Value);

/// <summary>
/// A generated request. <paramref name="Route"/> is the shape of the route it aims at, such as <c>/dav/{path}</c>, before
/// its path was mutated: findings are grouped by it.
/// </summary>
/// <param name="ExceedsLimit">Whether the body is above the server's limit for the route, so that a closed connection is an expected answer.</param>
/// <param name="BrokenAuthorization">The value sent when <paramref name="Credential"/> is <see cref="DavCredential.Broken"/>. It holds no secret.</param>
internal sealed record DavRequest(
    int Number,
    string Method,
    string Path,
    string Route,
    IReadOnlyList<DavHeader> Headers,
    ReadOnlyMemory<byte> Body,
    DavCredential Credential,
    string BrokenAuthorization,
    bool ExceedsLimit);

/// <summary>What the fuzzer knows of the instance: the addresses its requests aim at.</summary>
/// <param name="Origin">Scheme, host and port of the instance, without a final slash.</param>
/// <param name="UserName">The account the app passwords belong to.</param>
/// <param name="Folder">A folder of the home, seeded and put back during the run.</param>
/// <param name="File">A file of that folder.</param>
/// <param name="ShareNames">Names tried below <c>/dav-shares/</c>.</param>
/// <param name="CalendarPath">Path of a calendar, ending with a slash, or empty when calendars are switched off.</param>
/// <param name="AddressBookPath">Path of an address book, ending with a slash, or empty when calendars are switched off.</param>
/// <param name="CanaryUri"><c>file:///</c> address of the file whose content must never come back.</param>
/// <param name="LockTokens">Lock tokens the server handed out during the run.</param>
/// <param name="UploadIds">Uploads in parts the server began during the run.</param>
internal sealed record DavTargets(
    string Origin,
    string UserName,
    string Folder,
    string File,
    IReadOnlyList<string> ShareNames,
    string CalendarPath,
    string AddressBookPath,
    string CanaryUri,
    IReadOnlyList<string> LockTokens,
    IReadOnlyList<string> UploadIds);
