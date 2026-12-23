namespace Tidhold.Server.Hosting;

/// <summary>What the name of a tidholdctl request file may be (ADR 0039).</summary>
internal static class RequestFileName
{
    // The requests sit in the data directory itself, which the installation creates for the server's account alone. A folder
    // in the name would let a setting move them somewhere tidholdctl and the server do not agree on, or out of that directory.
    public static bool IsPlain(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not ("." or "..")
        && name.IndexOfAny(['/', '\\']) < 0
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
}
