using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// What a copy holds and how its check went, written as <c>manifest.json</c> at the root of the copy (ADR 0050). It is
/// the last file written: a copy without it was never finished.
/// </summary>
/// <param name="Format">Version of this layout, so that a later tidholdctl can read older copies.</param>
/// <param name="DatabaseFile">The database file of the server when the copy was made.</param>
/// <param name="Locations">The storage locations whose files are under <c>files/&lt;id&gt;</c>.</param>
/// <param name="Totals">Files and bytes of the copy, and how many were copied or linked from the previous copy.</param>
/// <param name="Check">The result of the check of the copy.</param>
internal sealed record BackupManifest(
    int Format,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    string DatabaseFile,
    string KeysDirectory,
    IReadOnlyList<BackupLocation> Locations,
    IReadOnlyList<string> SettingsPaths,
    BackupTotals Totals,
    BackupCheck Check)
{
    public const string FileName = "manifest.json";

    public const int CurrentFormat = 1;

    /// <summary>Largest manifest read. A copy with hundreds of problems still writes a few kilobytes.</summary>
    public const long MaximumBytes = 1 << 20;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// Whether every part a manifest holds is there. The destination can be written by the service account, and JSON leaves
    /// out what it does not name, so a manifest read back may lack parts that its type says are never null.
    /// </summary>
    public bool IsWellFormed() =>
        DatabaseFile is not null
        && KeysDirectory is not null
        && Locations is not null && Locations.All(location => location is { Id: not null, Name: not null, RootPath: not null })
        && SettingsPaths is not null && SettingsPaths.All(path => path is not null)
        && Totals is not null
        && Check is { DatabaseIntegrity: not null, Problems: not null } && Check.Problems.All(problem => problem is not null);
}

/// <summary>A storage location of the copied database, by the identifier that names its folder in the copy.</summary>
/// <param name="HasMarker">Whether the server wrote a file on the disk that names the location (ADR 0059).</param>
internal sealed record BackupLocation(string Id, string Name, string RootPath, bool HasMarker = false)
{
    /// <summary>Path of that file, the same as the server's.</summary>
    [JsonIgnore]
    public string MarkerPath => Path.Combine(RootPath, $".tidhold-location-{Guid.Parse(Id):N}");

    /// <summary>
    /// Whether the folder of the location is there without its disk. Linux keeps the folder a disk was mounted on, empty.
    /// </summary>
    public bool LacksItsDisk() => HasMarker && Directory.Exists(RootPath) && !File.Exists(MarkerPath);
}

/// <summary>Counts of a copy. <paramref name="SkippedLinks"/> are links found in the data, never followed.</summary>
internal sealed record BackupTotals(long Files, long Bytes, long CopiedFiles, long CopiedBytes, long LinkedFiles, long SkippedLinks)
{
    public static readonly BackupTotals Empty = new(0, 0, 0, 0, 0, 0);

    public BackupTotals Add(BackupTotals other) => new(
        Files + other.Files,
        Bytes + other.Bytes,
        CopiedFiles + other.CopiedFiles,
        CopiedBytes + other.CopiedBytes,
        LinkedFiles + other.LinkedFiles,
        SkippedLinks + other.SkippedLinks);
}

/// <summary>
/// The check of a copy: <c>PRAGMA integrity_check</c> on the copied database, and the hash of a sample of files compared
/// with their source. <paramref name="Problems"/> is empty when it passed. <paramref name="ProblemCount"/> counts every
/// problem, the ones left out of the list included. <paramref name="CopiedAgain"/> counts the files found damaged in the
/// previous copy and copied anew instead of linked.
/// </summary>
internal sealed record BackupCheck(bool Passed, string DatabaseIntegrity, int SampledFiles, IReadOnlyList<string> Problems, int ProblemCount, int CopiedAgain = 0);
