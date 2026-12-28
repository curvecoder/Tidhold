using System.Text.Json;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The installable app (ADR 0035): manifest, the worker that keeps the application shell, and the phone screens.</summary>
public sealed class InstallableAppTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    private const string IphoneAgent =
        "Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1";

    [Fact]
    public async Task HomePage_WhenOpened_LinksAManifestWhoseIconsLoad()
    {
        var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();

        await new HomePage(page).OpenAsync(fixture.BaseAddress);

        await Expect(page.Locator("link[rel='manifest']")).ToHaveAttributeAsync("href", "/manifest.webmanifest");
        var manifest = await ReadAsync(page, "/manifest.webmanifest");
        Assert.True(manifest.Ok);
        Assert.StartsWith("application/manifest+json", manifest.Type, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(manifest.Text);
        Assert.Equal("Tidhold", document.RootElement.GetProperty("name").GetString());
        foreach (var icon in document.RootElement.GetProperty("icons").EnumerateArray())
        {
            var source = icon.GetProperty("src").GetString() ?? string.Empty;
            Assert.True((await ReadAsync(page, source)).Ok, $"{source} must load");
        }

        await context.DisposeAsync();
    }

    // Read by the browser: the requests of Playwright itself do not trust the development certificate on Linux.
    private static async Task<(bool Ok, string Type, string Text)> ReadAsync(IPage page, string path)
    {
        var answer = await page.EvaluateAsync<string[]>(
            "async path => { const answer = await fetch(path); return [String(answer.ok), answer.headers.get('content-type') ?? '', await answer.text()] }", path);
        return (string.Equals(answer[0], "true", StringComparison.Ordinal), answer[1], answer[2]);
    }

    [Fact]
    public async Task ServiceWorker_WhenFilesWereBrowsed_KeepsTheShellOnlyAndForgetsItAtSignOut()
    {
        var (context, page) = await fixture.SignInNewUserAsync("shellcache");
        await page.EvaluateAsync("navigator.serviceWorker.ready");
        await page.ReloadAsync();
        await FilesPage.OpenAsync(page, fixture.BaseAddress);

        var kept = await KeptPathsAsync(page);

        Assert.Contains("/", kept, StringComparer.Ordinal);
        Assert.Contains(kept, path => path.StartsWith("/assets/", StringComparison.Ordinal));
        Assert.All(kept, path => Assert.True(IsShellFile(path), $"{path} is not part of the application shell"));

        await new HeaderBar(page).SignOutAsync();
        await Expect(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign in", Exact = true })).ToBeVisibleAsync();
        // The caches are cleared while the sign-out request runs, so the check waits for it rather than reading once.
        await page.WaitForFunctionAsync("async () => (await caches.keys()).length === 0");
        await context.DisposeAsync();
    }

    [Fact]
    public async Task ServiceWorker_WhenTheRequestLimitIsReached_ShowsThePageThatExplainsIt()
    {
        var (context, page) = await fixture.SignInNewUserAsync("limited");
        await using var _ = context;
        await page.EvaluateAsync("navigator.serviceWorker.ready");
        await page.ReloadAsync();
        await fixture.LimitRequestsAsync("limited", 1);

        await page.ReloadAsync();
        await page.ReloadAsync();

        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Too many requests", Exact = true })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task ServiceWorker_WhenTheServerIsOutOfReach_OpensAScreenFetchedOnDemand()
    {
        var (context, page) = await fixture.SignInNewUserAsync("shelloffline");
        await using var _ = context;
        await page.EvaluateAsync("navigator.serviceWorker.ready");
        await page.ReloadAsync();
        await FilesPage.OpenAsync(page, fixture.BaseAddress);

        // The trash screen comes in its own file, never fetched yet by this page: only the worker's copy can open it.
        await context.SetOfflineAsync(true);
        await page.EvaluateAsync("location.hash = '#/trash'");

        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Trash", Exact = true })).ToBeVisibleAsync();
        await context.SetOfflineAsync(false);
    }

    [Fact]
    public async Task PhoneBrowser_WhenSignedIn_OffersThePhotoPickerAndTheHomeScreenSteps()
    {
        var context = await fixture.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            Locale = "en-US",
            UserAgent = IphoneAgent,
            IsMobile = true,
            HasTouch = true,
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
        });
        var page = await context.NewPageAsync();
        var password = $"phone-{Guid.NewGuid():N}";
        await fixture.InviteAndChoosePasswordAsync(page, "phoneuser", "phoneuser", password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync("phoneuser", password);
        await Expect(TidholdE2EFixture.SignedInAs(page, "phoneuser")).ToBeVisibleAsync();

        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.OpenNewMenuAsync();
        await Expect(files.NewMenuItem("Upload photos")).ToBeVisibleAsync();
        var photos = page.GetByLabel("Upload photos", new PageGetByLabelOptions { Exact = true });
        await Expect(photos).ToHaveAttributeAsync("accept", "image/*,video/*");
        await Expect(photos).ToHaveAttributeAsync("multiple", string.Empty);

        await AccountPage.OpenAsync(page, fixture.BaseAddress);
        await Expect(page.GetByTestId("install-app")).ToContainTextAsync("Share, then Add to Home Screen");
        await context.DisposeAsync();
    }

    private static async Task<IReadOnlyList<string>> KeptPathsAsync(IPage page) =>
        await page.EvaluateAsync<string[]>(
            """
            async () => {
              const paths = []
              for (const name of await caches.keys()) {
                const cache = await caches.open(name)
                for (const request of await cache.keys()) {
                  paths.push(new URL(request.url).pathname)
                }
              }
              return paths
            }
            """);

    private static bool IsShellFile(string path) =>
        path is "/" or "/manifest.webmanifest" or "/favicon.svg"
        || path.StartsWith("/assets/", StringComparison.Ordinal)
        || path.StartsWith("/icons/", StringComparison.Ordinal);
}
