using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Tidhold.SecurityScan.Tests;

/// <summary>A Tidhold instance in memory with its own data folder, as the security script starts one.</summary>
internal sealed class ScanTargetFactory : WebApplicationFactory<Program>
{
    public string DataDirectory { get; } = Directory.CreateTempSubdirectory("tidhold-scan-target-").FullName;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Tidhold:Storage:DataDirectory", DataDirectory);
        builder.UseSetting("Tidhold:Security:LogFile", Path.Combine(DataDirectory, "security.log"));
        builder.UseSetting("Tidhold:ApiDocument:Enabled", "true");
        // Checked on every request, so that a renewed security stamp ends the session at once instead of within a minute.
        builder.UseSetting("Tidhold:Accounts:SessionValidationInterval", "00:00:00");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        // Pooled SQLite connections keep the database file open, and Windows refuses to delete an open file.
        SqliteConnection.ClearAllPools();
        Directory.Delete(DataDirectory, recursive: true);
    }
}
