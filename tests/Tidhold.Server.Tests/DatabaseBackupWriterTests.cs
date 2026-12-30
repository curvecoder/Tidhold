using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

/// <summary>The copy of the database made before an update changes it, which a rollback puts back.</summary>
public sealed class DatabaseBackupWriterTests
{
    [Fact]
    public void Write_WhenTheCopyFails_LeavesNoFileARollbackWouldTake()
    {
        var folder = Directory.CreateTempSubdirectory("tidhold-backup-writer-");
        try
        {
            var location = new DatabaseLocation(
                Options.Create(new StorageOptions { DataDirectory = folder.FullName }), Options.Create(new DatabaseOptions()));
            File.WriteAllText(location.DatabasePath, new string('x', 8192));
            var writer = new DatabaseBackupWriter(location, TimeProvider.System);

            var write = () => writer.Write();

            write.Should().Throw<SqliteException>();
            Directory.EnumerateFiles(location.BackupDirectory).Should().BeEmpty();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
