using Microsoft.Extensions.Options;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl;

/// <summary>
/// The installation folder (ADR 0012): releases side by side under releases/, the active one named in current-release
/// and the one before in previous-release. Each file is replaced by a rename, so a reader never sees half a name.
/// A crash between the two renames can leave previous-release equal to current-release, which rollback then refuses.
/// </summary>
internal sealed class ReleaseLayout(IOptions<ReleasesOptions> options, TimeProvider timeProvider)
{
    public const string ReleasesFolder = "releases";
    public const string CurrentFile = "current-release";
    public const string PreviousFile = "previous-release";
    public const string ManifestFile = "release.json";

    /// <summary>There from the start of a restore until one ends well: without it, files may be missing.</summary>
    public const string RestoreFile = "restore-unfinished";
    private const string LockFile = ".tidholdctl.lock";

    public string Root => options.Value.InstallDirectory;

    public string ReleasesDirectory => Path.Combine(Root, ReleasesFolder);

    public ReleaseVersion? Current => Read(CurrentFile);

    public ReleaseVersion? Previous => Read(PreviousFile);

    /// <summary>When current-release was last written, or null when no release is active.</summary>
    public DateTime? CurrentSinceUtc => File.Exists(PathOf(CurrentFile)) ? File.GetLastWriteTimeUtc(PathOf(CurrentFile)) : null;

    public string FolderOf(ReleaseVersion version) => Path.Combine(ReleasesDirectory, version.Value);

    public bool IsInstalled(ReleaseVersion version) => File.Exists(Path.Combine(FolderOf(version), ManifestFile));

    /// <summary>Why an update to the version named <paramref name="text"/> would be refused, or null when it may be installed.</summary>
    public string? FindRefusal(string text) =>
        ReleaseVersion.TryParse(text) is { } version ? FindRefusal(version, allowDowngrade: false) : $"{text} is not a release version.";

    /// <summary>Why an update to <paramref name="version"/> is refused, or null when it may be installed.</summary>
    public string? FindRefusal(ReleaseVersion version, bool allowDowngrade)
    {
        if (IsRestoreUnfinished)
        {
            return UnfinishedRestore;
        }

        if (version == Current)
        {
            return $"Release {version} is already running.";
        }

        if (version == Previous)
        {
            return $"Release {version} is already installed: use rollback to return to it.";
        }

        // A pruned release would otherwise install again with the flaws its successors fixed (ADR 0017).
        return !allowDowngrade && Current is { } running && version.IsOlderThan(running)
            ? $"Release {version} is older than the running release {running}: use rollback, or update with --allow-downgrade."
            : null;
    }

    /// <summary>Names the active and the previous release.</summary>
    public void Point(ReleaseVersion active, ReleaseVersion? before)
    {
        if (before is null)
        {
            File.Delete(PathOf(PreviousFile));
        }
        else
        {
            Write(PreviousFile, before);
        }

        Write(CurrentFile, active);
    }

    /// <summary>Removes a release that never ran and the pointers to it, when no release was active before it.</summary>
    public void Forget(ReleaseVersion version)
    {
        File.Delete(PathOf(CurrentFile));
        File.Delete(PathOf(PreviousFile));
        Directory.Delete(FolderOf(version), recursive: true);
    }

    /// <summary>Installed releases, the most recently installed first.</summary>
    public IReadOnlyList<ReleaseVersion> Installed()
    {
        if (!Directory.Exists(ReleasesDirectory))
        {
            return [];
        }

        return Directory.EnumerateDirectories(ReleasesDirectory)
            .Select(folder => (Version: ReleaseVersion.TryParse(Path.GetFileName(folder)), Manifest: Path.Combine(folder, ManifestFile)))
            .Where(entry => entry.Version is not null && File.Exists(entry.Manifest))
            .OrderByDescending(entry => File.GetLastWriteTimeUtc(entry.Manifest))
            .Select(entry => entry.Version)
            .OfType<ReleaseVersion>()
            .ToList();
    }

    /// <summary>Records the installation time in the manifest's date, which orders releases for prune.</summary>
    public void MarkInstalled(ReleaseVersion version) =>
        File.SetLastWriteTimeUtc(Path.Combine(FolderOf(version), ManifestFile), timeProvider.GetUtcNow().UtcDateTime);

    /// <summary>Whether a restore stopped half-way, and none succeeded since.</summary>
    public bool IsRestoreUnfinished => File.Exists(PathOf(RestoreFile));

    /// <summary>What an operation that would start the server answers meanwhile. The script that starts it refuses too.</summary>
    public string UnfinishedRestore =>
        $"A restore did not end well, so files may be missing, and the server does not start until one succeeds: run tidholdctl restore again. To start it as it is, delete {PathOf(RestoreFile)}, then run systemctl start tidhold.";

    /// <summary>Written to the disk at once: after a power cut, the server must not start on half of a restore.</summary>
    public void NoteRestore(bool isUnfinished)
    {
        if (isUnfinished == IsRestoreUnfinished)
        {
            return;
        }

        if (isUnfinished)
        {
            File.WriteAllText(PathOf(RestoreFile), string.Empty);
            OwnerOnlyFiles.FlushDisks();
        }
        else
        {
            // The files that were put back first, then the end of the restore.
            OwnerOnlyFiles.FlushDisks();
            File.Delete(PathOf(RestoreFile));
        }
    }

    /// <summary>Takes the lock that keeps two operations from running at once, or returns null when another holds it.</summary>
    public FileStream? TryLock()
    {
        Directory.CreateDirectory(ReleasesDirectory);
        try
        {
            return new FileStream(PathOf(LockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            // Another tidholdctl holds the file: the caller reports it and changes nothing.
            return null;
        }
    }

    private string PathOf(string name) => Path.Combine(Root, name);

    private ReleaseVersion? Read(string name)
    {
        var path = PathOf(name);
        return File.Exists(path) ? ReleaseVersion.TryParse(File.ReadAllText(path).Trim()) : null;
    }

    private void Write(string name, ReleaseVersion version)
    {
        var path = PathOf(name);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, version.Value + "\n");
        File.SetLastWriteTimeUtc(temporary, timeProvider.GetUtcNow().UtcDateTime);
        File.Move(temporary, path, overwrite: true);
    }
}
