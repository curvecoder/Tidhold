namespace Tidhold.Ctl;

/// <summary>
/// A request tidholdctl leaves in the server's data folder for the server to apply at its next start (ADR 0039, ADR 0040).
/// </summary>
/// <param name="Path">Where the server looks for the request.</param>
/// <param name="SettingName">The setting of tidholdctl that names <paramref name="Path"/>, for the messages.</param>
/// <param name="Content">What the request asks, as the server reads it.</param>
/// <param name="NotTaken">What to tell when the server started but left the request in place.</param>
internal sealed record StartRequest(string Path, string SettingName, string Content, string NotTaken)
{
    /// <summary>Permissions of a written request: root changes it, the server's account reads it.</summary>
    public const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    /// <summary>
    /// Where the server moves a request it read but cannot apply, such as a recovery for an account that does not exist. The
    /// reason is in its log only: tidholdctl runs as root and does not read a file the server's account could have replaced
    /// with a link.
    /// </summary>
    public string RefusedPath => Path + ".refused";
}
