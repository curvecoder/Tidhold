using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Tests;

/// <summary>
/// A server's data in a temporary folder: a database naming two storage locations, their files, the keys folder and a
/// settings folder, plus an empty backup destination on "another disk".
/// </summary>
internal sealed class BackupFixture : IDisposable
{
    public static readonly Guid DefaultLocation = Guid.Parse("0b5c9a54-2d0e-4c83-9f0e-6b1d3f6a7c01");
    public static readonly Guid PhotosLocation = Guid.Parse("7e2f1c33-8a4b-4d5e-b6c7-d8e9f0a1b2c3");

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("tidholdctl-backups-");

    public BackupFixture(int copiesToKeep = 3, int checkSampleSize = 100, string? destination = null)
    {
        Clock.SetUtcNow(new DateTimeOffset(2026, 12, 23, 3, 30, 0, TimeSpan.Zero));
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Destination);
        Releases = Options.Create(new ReleasesOptions
        {
            InstallDirectory = Path.Combine(Root, "install"),
            DatabaseFile = DatabaseFile,
            BackupDirectory = Path.Combine(Data, "backups"),
        });
        Backups = Options.Create(new BackupsOptions
        {
            Destination = destination ?? Destination,
            CopiesToKeep = copiesToKeep,
            CheckSampleSize = checkSampleSize,
            KeysDirectory = Path.Combine(Data, "keys"),
            SettingsPaths = [Settings],
            SystemdDirectory = Path.Combine(Root, "systemd"),
            SystemctlPath = Path.Combine(Root, "systemctl"),
        });
        CreateDatabase();
        Write(Path.Combine(DefaultRoot, "ana", "notes.txt"), "shopping list");
        Write(Path.Combine(DefaultRoot, "ana", "trips", "map.txt"), "north");
        Write(Path.Combine(PhotosRoot, "ben", "beach.jpg"), "sand and sea");
        Write(Path.Combine(Data, "keys", "key-1.xml"), "<key />");
        Write(Path.Combine(Data, "cache", "thumbnail.webp"), "not copied");
        Write(Path.Combine(Settings, "tidhold.json"), "{}");
        Layout = new ReleaseLayout(Releases, Clock);
        Status = new BackupStatusRecorder(Releases, Output);
        Catalog = new BackupCatalog(Backups, Output);
        Writer = new BackupWriter(Backups, Releases, Catalog, Layout, new TreeCopier(Linker), Status, Output, Clock);
        Restorer = new BackupRestorer(Backups, Releases, Catalog, Output, Clock);
    }

    public string Root => _directory.FullName;

    public string Data => Path.Combine(Root, "data");

    public string DatabaseFile => Path.Combine(Data, "tidhold.db");

    public string DefaultRoot => Path.Combine(Data, "files");

    public string PhotosRoot => Path.Combine(Root, "disk2", "photos");

    public string Settings => Path.Combine(Root, "etc", "tidhold");

    public string Destination => Path.Combine(Root, "backup-disk", "tidhold");

    public string StatusFile => Path.Combine(Data, BackupStatus.FileName);

    public FakeTimeProvider Clock { get; } = new();

    public ReleaseLayout Layout { get; }

    public RecordingFileLinker Linker { get; } = new();

    public IOptions<ReleasesOptions> Releases { get; }

    public IOptions<BackupsOptions> Backups { get; }

    public StringWriter Output { get; } = new();

    public BackupStatusRecorder Status { get; }

    public BackupCatalog Catalog { get; }

    public BackupWriter Writer { get; }

    public BackupRestorer Restorer { get; }

    public static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? path);
        File.WriteAllText(path, content);
    }

    /// <summary>Makes a copy, then moves the clock a day on so that the next copy gets another name.</summary>
    public async Task<string> BackUpAsync()
    {
        var written = await Writer.WriteAsync(TestContext.Current.CancellationToken);
        var name = Catalog.List().FirstOrDefault()?.Name ?? string.Empty;
        Clock.Advance(TimeSpan.FromDays(1));
        return written ? name : throw new InvalidOperationException(Output.ToString());
    }

    public string CopyFolder(string name) => Path.Combine(Destination, name);

    /// <summary>Runs a statement on the live database, as the server would.</summary>
    public void Execute(string statement)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabaseFile, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = statement;
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        Output.Dispose();
        Remove(_directory);
    }

    private static void Remove(DirectoryInfo folder)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            switch (entry)
            {
                case DirectoryInfo { LinkTarget: not null } link:
                    link.Delete();
                    break;
                case DirectoryInfo child:
                    Remove(child);
                    break;
                default:
                    entry.Attributes = FileAttributes.Normal;
                    entry.Delete();
                    break;
            }
        }

        folder.Delete();
    }

    /// <summary>
    /// Makes the next copy fail its check: a file copied in that backup, not linked, no longer holds what was written, so the
    /// disk cannot be trusted. <paramref name="previous"/> is the copy it links to.
    /// </summary>
    public void DamageTheNextCopy(string previous) => Linker.Before = existing =>
    {
        if (existing.EndsWith("key-1.xml", StringComparison.Ordinal))
        {
            var copies = Directory.GetFiles(Destination, "notes.txt", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None });
            File.WriteAllText(copies.Single(copy => !copy.Contains(previous, StringComparison.Ordinal)), "damaged");
        }

        return !existing.EndsWith("notes.txt", StringComparison.Ordinal);
    };

    /// <summary>Adds what a server that marks its disks writes: the column, and the file of each location.</summary>
    public void MarkLocations()
    {
        Execute("ALTER TABLE StorageLocations ADD COLUMN Marker INTEGER NOT NULL DEFAULT 2");
        File.WriteAllText(MarkerOf(DefaultRoot, DefaultLocation), string.Empty);
        File.WriteAllText(MarkerOf(PhotosRoot, PhotosLocation), string.Empty);
    }

    public static string MarkerOf(string root, Guid location) => Path.Combine(root, $".tidhold-location-{location:N}");

    private void CreateDatabase()
    {
        Execute("PRAGMA journal_mode = WAL");
        Execute("CREATE TABLE StorageLocations (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, RootPath TEXT NOT NULL, IsDefault INTEGER NOT NULL, CreatedAt INTEGER NOT NULL)");
        Execute("CREATE TABLE Notes (Text TEXT NOT NULL)");
        Execute($"INSERT INTO StorageLocations VALUES ('{DefaultLocation.ToString().ToUpperInvariant()}', 'Data disk', '{DefaultRoot.Replace("'", "''", StringComparison.Ordinal)}', 1, 0)");
        Execute($"INSERT INTO StorageLocations VALUES ('{PhotosLocation.ToString().ToUpperInvariant()}', 'Photos', '{PhotosRoot.Replace("'", "''", StringComparison.Ordinal)}', 0, 0)");
        Execute("INSERT INTO Notes VALUES ('before the copy')");
    }

    /// <summary>Links by copying, and records each link, so that tests on any system see which files were linked.</summary>
    internal sealed class RecordingFileLinker : IFileLinker
    {
        public List<(string Existing, string Link)> Links { get; } = [];

        /// <summary>When set, a linked file gets this content instead, as a disk that damaged the copy would.</summary>
        public string? Corruption { get; set; }

        /// <summary>Runs before each link, and tells whether the link can be made.</summary>
        public Func<string, bool> Before { get; set; } = _ => true;

        public bool TryLink(string existing, string link)
        {
            if (!Before(existing))
            {
                return false;
            }

            Links.Add((existing, link));
            if (Corruption is { } damaged)
            {
                File.WriteAllText(link, damaged);
            }
            else
            {
                File.Copy(existing, link);
            }

            File.SetLastWriteTimeUtc(link, File.GetLastWriteTimeUtc(existing));
            return true;
        }
    }
}
