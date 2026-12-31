using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Tests;

/// <summary>
/// Hosts the server in memory with its own data directory, deleted when the factory is disposed.
/// The security log goes to a separate folder so tests can read it once the host has stopped and flushed it.
/// </summary>
public sealed class TidholdServerFactory(
    IReadOnlyDictionary<string, string>? settings = null,
    Action<IServiceCollection>? configureServices = null,
    string? contentRoot = null) : WebApplicationFactory<Program>
{
    private readonly string _logDirectory = Directory.CreateTempSubdirectory("tidhold-log-").FullName;
    private bool _keepLogUntilRead;

    public string DataDirectory { get; } = Directory.CreateTempSubdirectory("tidhold-tests-").FullName;

    public string SecurityLogPath => Path.Combine(_logDirectory, "security.log");

    /// <summary>Removes the data directory while the server runs, as an unmounted disk would.</summary>
    public void DeleteDataDirectory()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(DataDirectory, recursive: true);
    }

    /// <summary>Stops the server, which writes every queued event, then returns the lines of the security log.</summary>
    public async Task<string[]> StopAndReadSecurityLogAsync(CancellationToken cancellationToken)
    {
        _keepLogUntilRead = true;
        await DisposeAsync().ConfigureAwait(false);
        try
        {
            return File.Exists(SecurityLogPath) ? await File.ReadAllLinesAsync(SecurityLogPath, cancellationToken).ConfigureAwait(false) : [];
        }
        finally
        {
            Directory.Delete(_logDirectory, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (contentRoot is not null)
        {
            builder.UseContentRoot(contentRoot);
        }

        builder.UseSetting("Tidhold:Storage:DataDirectory", DataDirectory);
        builder.UseSetting("Tidhold:Security:LogFile", SecurityLogPath);
        foreach (var (key, value) in settings ?? new Dictionary<string, string>(StringComparer.Ordinal))
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services => services.AddTransient<IStartupFilter, TestClientAddressFilter>());

        // The tests write request files as their own account, which the Linux check refuses for not being root.
        // RequestFileAuthorCheckTests covers that check, and the tests that need a refusal put their own check in place.
        builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<IRequestFileAuthorCheck, PortableRequestFileAuthorCheck>()));
        if (configureServices is not null)
        {
            builder.ConfigureTestServices(configureServices);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
        {
            return;
        }

        // Pooled SQLite connections keep the database file open, and Windows refuses to delete an open file.
        SqliteConnection.ClearAllPools();

        foreach (var directory in _keepLogUntilRead ? [DataDirectory] : new[] { DataDirectory, _logDirectory })
        {
            DeleteOnceFree(directory);
        }
    }

    // A client that ends gives up its request, which the server may still be finishing.
    private static void DeleteOnceFree(string directory)
    {
        var waited = Stopwatch.StartNew();
        while (Directory.Exists(directory))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException) when (waited.Elapsed < TimeSpan.FromSeconds(5))
            {
                // Tried again until the limit, after which the failure is told.
                Thread.Sleep(50);
                SqliteConnection.ClearAllPools();
            }
        }
    }
}
