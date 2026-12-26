using System.Text;
using AwesomeAssertions;
using Microsoft.Playwright;
using NetVips;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Thumbnails, document previews and the explorer on a phone (ADR 0011).</summary>
public sealed class PreviewFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task OpenFolder_WhenItHoldsAnImage_ShowsItsThumbnail()
    {
        var name = $"photo-{Guid.NewGuid():N}"[..14] + ".png";
        var files = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        using var image = Image.Black(120, 80) + 90;

        await files.UploadAsync(name, image.WriteToBuffer(".png"));

        await Expect(files.Thumbnail(name)).ToBeVisibleAsync();
        // The thumbnail is made on its first request: visible as soon as the element exists, loaded only later. A broken
        // image is complete too, so its width is what tells a real thumbnail.
        await Expect(files.Thumbnail(name)).ToHaveJSPropertyAsync("complete", true);
        (await files.Thumbnail(name).EvaluateAsync<int>("image => image.naturalWidth")).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Preview_WhenTheFileIsAPdf_OpensItInANewTabAsPdf()
    {
        var name = $"report-{Guid.NewGuid():N}"[..15] + ".pdf";
        var page = await fixture.GetAdministratorPageAsync();
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.UploadAsync(name, Encoding.ASCII.GetBytes("%PDF-1.4 report"));

        await Expect(files.PreviewLink(name)).ToHaveAttributeAsync("target", "_blank");
        var answer = await page.EvaluateAsync<string[]>(
            "async url => { const response = await fetch(url); return [String(response.status), response.headers.get('content-type') ?? ''] }",
            await files.PreviewLink(name).GetAttributeAsync("href"));

        answer.Should().Equal("200", "application/pdf");
    }

    [Fact]
    public async Task Preview_WhenTheDeviceIsAPhone_ShowsTheDocumentInTidhold()
    {
        await using var phone = await UploadAndOpenOnAPhoneAsync("letter", SamplePdf.WithPages("First page", "Second page", "Third page"));

        await Expect(phone.Viewer.PageCount).ToHaveTextAsync("3 pages");
        await Expect(phone.Viewer.DrawnPage(1)).ToBeVisibleAsync();
        (await phone.Viewer.HasInkAsync(1)).Should().BeTrue("the text of the page must be drawn, not only its white background");
        // The third page starts below the screen: it is ready before the person scrolls to it.
        await Expect(phone.Viewer.DrawnPage(3)).ToHaveCountAsync(1);
        phone.Context.Pages.Should().ContainSingle("a new window of the installed app has no session");
        phone.Errors.Should().BeEmpty("the viewer must work under the security policy");
        await phone.Viewer.CloseAsync();
        await Expect(phone.Viewer.Panel).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Preview_WhenTheDocumentCannotBeRead_SaysSoAndOffersTheDownload()
    {
        await using var phone = await UploadAndOpenOnAPhoneAsync("broken", Encoding.ASCII.GetBytes("%PDF-1.4 nothing else"));

        await Expect(phone.Viewer.Error).ToContainTextAsync("This document cannot be shown");
        await Expect(phone.Viewer.Download).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Preview_WhenGoingBack_ClosesTheDocument()
    {
        await using var phone = await UploadAndOpenOnAPhoneAsync("back", SamplePdf.WithPages("Only page"));
        await Expect(phone.Viewer.DrawnPage(1)).ToBeVisibleAsync();

        await phone.Page.EvaluateAsync("location.hash = '#/files/another-folder'");

        await Expect(phone.Viewer.Panel).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Preview_WhenThePhoneBackButtonIsPressed_ClosesTheDocumentAndStaysOnTheSamePage()
    {
        await using var phone = await UploadAndOpenOnAPhoneAsync("back-button", SamplePdf.WithPages("Only page"));
        await Expect(phone.Viewer.DrawnPage(1)).ToBeVisibleAsync();
        var address = phone.Page.Url;

        await phone.Page.GoBackAsync();

        await Expect(phone.Viewer.Panel).ToBeHiddenAsync();
        phone.Page.Url.Should().Be(address);
    }

    [Fact]
    public async Task Preview_WhenClosedWithItsButton_LeavesNoExtraStepForTheBackButton()
    {
        await using var phone = await UploadAndOpenOnAPhoneAsync("close-button", SamplePdf.WithPages("Only page"));
        await Expect(phone.Viewer.DrawnPage(1)).ToBeVisibleAsync();

        await phone.Viewer.CloseAsync();

        await Expect(phone.Viewer.Panel).ToBeHiddenAsync();
        await phone.Page.WaitForFunctionAsync("() => history.state?.openViewer !== true");
    }

    [Fact]
    public async Task Preview_WhenZoomed_StaysOnThePageBeingRead()
    {
        await using var phone = await UploadAndOpenOnAPhoneAsync("long", SamplePdf.WithPages([.. Enumerable.Range(1, 20).Select(number => $"Page {number}")]));
        await phone.Viewer.Sheet(10).EvaluateAsync("sheet => sheet.scrollIntoView({ block: 'start' })");
        await Expect(phone.Viewer.DrawnPage(10)).ToBeVisibleAsync();

        await phone.Viewer.ZoomInAsync();

        await Expect(phone.Viewer.Sheet(10)).ToBeInViewportAsync();
        await Expect(phone.Viewer.DrawnPage(10)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Preview_WhenTheNetworkFailsWhileReading_OffersToTryAgain()
    {
        await using var phone = await UploadAndOpenOnAPhoneAsync("network", SamplePdf.WithHeavyPages(count: 12, bytesPerPage: 1_000_000));
        await Expect(phone.Viewer.DrawnPage(1)).ToBeVisibleAsync();
        await phone.Page.RouteAsync("**/api/files/preview*", route => route.AbortAsync());

        await phone.Viewer.Sheet(9).EvaluateAsync("sheet => sheet.scrollIntoView({ block: 'start' })");

        await Expect(phone.Viewer.Error).ToContainTextAsync("Some pages could not be loaded");
        await phone.Page.UnrouteAsync("**/api/files/preview*");
        await phone.Viewer.TryAgainAsync();
        await Expect(phone.Viewer.DrawnPage(9)).ToBeVisibleAsync();
        await Expect(phone.Viewer.Error).ToBeHiddenAsync();
    }

    [Fact]
    public async Task OpenFolder_WhenTheScreenIsAPhone_FitsWithoutScrollingSideways()
    {
        var name = $"a-rather-long-file-name-{Guid.NewGuid():N}.txt";
        var administrator = await fixture.GetAdministratorPageAsync();
        var phone = await administrator.Context.NewPageAsync();
        await phone.SetViewportSizeAsync(375, 812);
        var files = await FilesPage.OpenAsync(phone, fixture.BaseAddress);

        await files.UploadAsync(name, [1, 2, 3]);

        // Naming the elements that stick out tells which part of the screen to fix when this fails.
        (await phone.EvaluateAsync<string[]>(
            "() => [...document.querySelectorAll('body *')].filter(e => e.getBoundingClientRect().right > document.documentElement.clientWidth + 0.5)"
            + ".map(e => e.tagName + '.' + (e.className.baseVal ?? e.className) + ' ' + Math.round(e.getBoundingClientRect().right))"))
            .Should().BeEmpty();
        (await phone.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth")).Should().BeTrue();
        await Expect(files.Table.GetByRole(AriaRole.Columnheader, new() { Name = "Size" })).ToBeHiddenAsync();
        await phone.CloseAsync();
    }

    private async Task<PhoneReader> UploadAndOpenOnAPhoneAsync(string prefix, byte[] document)
    {
        var name = $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)] + ".pdf";
        var administrator = await fixture.GetAdministratorPageAsync();
        await (await FilesPage.OpenAsync(administrator, fixture.BaseAddress)).UploadAsync(name, document);
        var context = await fixture.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            Locale = "en-US",
            IsMobile = true,
            HasTouch = true,
            ViewportSize = new ViewportSize { Width = 375, Height = 812 },
            StorageState = await administrator.Context.StorageStateAsync(),

            // Requests that pass through a worker would escape the network failure a test simulates.
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, message) =>
        {
            if (string.Equals(message.Type, "error", StringComparison.Ordinal))
            {
                errors.Add(message.Text);
            }
        };
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.PreviewLink(name).ClickAsync();
        return new PhoneReader(context, page, new DocumentViewerPanel(page, name), errors);
    }

    private sealed record PhoneReader(IBrowserContext Context, IPage Page, DocumentViewerPanel Viewer, IReadOnlyList<string> Errors) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }
}
