using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Tidhold.Server.Tests;

/// <summary>Hosts the server in memory with its own data directory, deleted when the factory is disposed.</summary>
public sealed class TidholdServerFactory : WebApplicationFactory<Program>
{
    public TidholdServerFactory()
    {
        DataDirectory = Directory.CreateTempSubdirectory("tidhold-tests-").FullName;
    }

    public string DataDirectory { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Tidhold:Storage:DataDirectory", DataDirectory);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(DataDirectory))
        {
            Directory.Delete(DataDirectory, recursive: true);
        }
    }
}
