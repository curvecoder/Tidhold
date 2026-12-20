namespace Tidhold.Server.Security;

/// <summary>Where the keys that protect sessions, anti-forgery tokens and account links are kept (ADR 0016).</summary>
internal sealed class KeyStorageOptions
{
    public const string SectionName = "Tidhold:DataProtection";

    /// <summary>Folder of the key files; empty means <c>keys</c> under the data directory, so backups take them along.</summary>
    public string KeysDirectory { get; set; } = string.Empty;
}
