using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Playwright;

namespace Tidhold.Tests.E2E;

/// <summary>Runs the server on a real Kestrel port with its own data directory, and one headless Chromium for all tests.</summary>
public sealed class TidholdE2EFixture : IAsyncLifetime
{
    private readonly KestrelServerFactory _factory = new();
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public IBrowser Browser => _browser ?? throw new InvalidOperationException("The browser is created by InitializeAsync.");

    public Uri BaseAddress => _factory.ClientOptions.BaseAddress;

    public async ValueTask InitializeAsync()
    {
        _factory.UseKestrel(0);
        _factory.StartServer();
        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
        await _factory.DisposeAsync();
    }

    private sealed class KestrelServerFactory : WebApplicationFactory<Program>
    {
        private readonly string _dataDirectory = Directory.CreateTempSubdirectory("tidhold-e2e-").FullName;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Tidhold:Storage:DataDirectory", _dataDirectory);
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            // Pooled SQLite connections keep the database file open, and Windows refuses to delete an open file.
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(_dataDirectory))
            {
                Directory.Delete(_dataDirectory, recursive: true);
            }
        }
    }
}
