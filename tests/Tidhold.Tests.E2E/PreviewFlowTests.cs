using System.Text;
using AwesomeAssertions;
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
        await Expect(files.Table.GetByRole(Microsoft.Playwright.AriaRole.Columnheader, new() { Name = "Size" })).ToBeHiddenAsync();
        await phone.CloseAsync();
    }
}
