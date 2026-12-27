using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Tidhold.Server.Blocking;
using Tidhold.Server.Data;
using Tidhold.Server.Network;
using Tidhold.Tests.E2E.Pages;

namespace Tidhold.Tests.E2E;

/// <summary>
/// Runs the server on a real Kestrel port with its own data directory, and one headless Chromium for all tests. On request it
/// also sets the instance up and keeps one page signed in as administrator with a passkey, which administration requires.
/// </summary>
public sealed class TidholdE2EFixture : IAsyncLifetime
{
    public const string AdministratorUserName = "root";
    public const string AdministratorDisplayName = "Root Admin";

    private readonly KestrelServerFactory _factory = new();
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private Lazy<Task<IPage>>? _administratorPage;

    public IBrowser Browser => _browser ?? throw new InvalidOperationException("The browser is created by InitializeAsync.");

    /// <summary>The server address with the host name "localhost", the name of the certificate. WebAuthn also refuses an IP address.</summary>
    public Uri BaseAddress => new UriBuilder(_factory.ClientOptions.BaseAddress) { Host = "localhost" }.Uri;

    public string AdministratorPassword { get; } = $"E2E-{Guid.NewGuid():N}";

    public async ValueTask InitializeAsync()
    {
        // The server sets its cookies Secure and refuses plain HTTP, and the browser offers WebAuthn only on a page without
        // certificate error: the tests use HTTPS with the trusted .NET development certificate (dotnet dev-certs https --trust),
        // whose name, localhost, is the address the browser opens.
        _factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps()));
        _factory.StartServer();
        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        _administratorPage = new Lazy<Task<IPage>>(SetUpAdministratorAsync);
    }

    /// <summary>
    /// The page of the administrator, signed in with a passkey. The first call sets the instance up. A failed setup is reported
    /// to every later caller as it happened, since the setup code it consumed cannot be used again.
    /// </summary>
    public Task<IPage> GetAdministratorPageAsync() =>
        (_administratorPage ?? throw new InvalidOperationException("The fixture is initialized by InitializeAsync.")).Value;

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<IPage> SetUpAdministratorAsync()
    {
        var context = await NewContextAsync();
        var page = await context.NewPageAsync();
        await VirtualAuthenticator.AttachAsync(page);

        await page.GotoAsync(BaseAddress.ToString());
        var setupCode = await File.ReadAllTextAsync(Path.Combine(_factory.DataDirectory, "setup-code"));
        await new SetupPage(page).CreateAdministratorAsync(setupCode.Trim(), AdministratorUserName, AdministratorDisplayName, AdministratorPassword);
        await Assertions.Expect(SignedInAs(page, AdministratorDisplayName)).ToBeVisibleAsync();

        var account = await AccountPage.OpenAsync(page, BaseAddress);
        await account.AddPasskeyAsync("E2E authenticator", AdministratorPassword);
        await new HeaderBar(page).SignOutAsync();
        await new SignInPage(page).SignInWithPasskeyAsync();
        await Assertions.Expect(SignedInAs(page, AdministratorDisplayName)).ToBeVisibleAsync();
        return page;
    }

    /// <summary>Invites an account from the administration screen and chooses its password on <paramref name="page"/>.</summary>
    public async Task InviteAndChoosePasswordAsync(IPage page, string userName, string displayName, string password)
    {
        var administrator = await GetAdministratorPageAsync();
        var link = await (await AdministrationPage.OpenAsync(administrator, BaseAddress, "Users")).InviteAsync(userName, displayName);

        await page.GotoAsync(link);
        var linkPage = new LinkPage(page);
        await Assertions.Expect(linkPage.Heading).ToHaveTextAsync($"Welcome, {displayName}");

        // The token is a credential until used: the screen takes it out of the address and of the browser history.
        Assert.DoesNotContain(link[(link.LastIndexOf('/') + 1)..], page.Url, StringComparison.Ordinal);
        await linkPage.ChoosePasswordAsync(password);
        await Assertions.Expect(linkPage.Heading).ToHaveTextAsync("Password saved");
    }

    /// <summary>A new browser context signed in as a new account. The caller disposes the context.</summary>
    public async Task<(IBrowserContext Context, IPage Page)> SignInNewUserAsync(string userName)
    {
        var password = $"{userName}-{Guid.NewGuid():N}";
        var context = await NewContextAsync();
        var page = await context.NewPageAsync();
        await InviteAndChoosePasswordAsync(page, userName, userName, password);
        await (await SignInPage.OpenAsync(page, BaseAddress)).SignInWithPasswordAsync(userName, password);
        await Assertions.Expect(SignedInAs(page, userName)).ToBeVisibleAsync();
        return (context, page);
    }

    /// <summary>
    /// A browser context in <paramref name="locale"/>: the interface follows the browser language (ADR 0025), so the
    /// tests fix it instead of inheriting the language of the machine that runs them.
    /// </summary>
    public Task<IBrowserContext> NewContextAsync(string locale = "en-US") =>
        Browser.NewContextAsync(new BrowserNewContextOptions { Locale = locale });

    /// <summary>
    /// Reports lockouts of <paramref name="address"/> to the automatic ban, as the sign-in protection does (ADR 0039), and
    /// waits for the ban. The browser reaches the server from the loopback address, which is never banned, so a ban from
    /// another address cannot come from the pages.
    /// </summary>
    internal async Task BanAutomaticallyAsync(string address, int lockouts)
    {
        var network = $"{address}/32";
        var reports = _factory.Services.GetRequiredService<LockoutReports>();
        for (var lockout = 0; lockout < lockouts; lockout++)
        {
            reports.Report(new LockoutNotice(address, IPAddress.Parse(address), "/api/auth/sign-in"));
        }

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().BlockedNetworks.AnyAsync(entry => entry.IsAutomatic && entry.Network == network))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }

        throw new TimeoutException($"No automatic ban of {address} was written.");
    }

    /// <summary>Gives an account its own request limit, as an administrator does (ADR 0024), without saving it.</summary>
    internal async Task LimitRequestsAsync(string userName, int permits)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Users.SingleAsync(entry => entry.UserName == userName);
        _factory.Services.GetRequiredService<UserRequestLimits>().Set(user.Id, permits);
    }

    /// <summary>
    /// Stores a lockdown as <c>tidholdctl lockdown</c> leaves it (ADR 0040), without the restart and without signing
    /// anybody out, so the administrator page of the fixture stays signed in and sees the banner.
    /// </summary>
    internal async Task StoreLockdownAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        database.Lockdowns.Add(new ServerLockdown { StartedAt = DateTimeOffset.UtcNow, StartedBy = "tidholdctl" });
        await database.SaveChangesAsync();
    }

    /// <summary>
    /// Moves the expiry of the links to <paramref name="path"/> into the past, as days going by would. The interface only makes
    /// links that expire later, and the server keeps an expired link until its owner makes another one.
    /// </summary>
    internal async Task ExpireLinksAsync(string path, TimeSpan ago)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        foreach (var link in await database.PublicLinks.Where(entry => entry.Path == path).ToListAsync())
        {
            link.ExpiresAt = DateTimeOffset.UtcNow - ago;
        }

        await database.SaveChangesAsync();
    }

    /// <summary>The avatar button of the banner that opens the account menu, named after the person signed in.</summary>
    public static ILocator SignedInAs(IPage page, string displayName) =>
        page.GetByRole(AriaRole.Banner).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = displayName, Exact = true });

    private sealed class KestrelServerFactory : WebApplicationFactory<Program>
    {
        public string DataDirectory { get; } = Directory.CreateTempSubdirectory("tidhold-e2e-").FullName;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Tidhold:Storage:DataDirectory", DataDirectory);
            // The tests drive one account from several pages far faster than a person, and the documentation run reloads
            // its pages dozens of times a minute: the request limit of a real instance would refuse them part way.
            builder.UseSetting("Tidhold:RateLimiting:PermitLimit", "3000");
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            // Pooled SQLite connections keep the database file open, and Windows refuses to delete an open file.
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(DataDirectory))
            {
                Directory.Delete(DataDirectory, recursive: true);
            }
        }
    }
}
