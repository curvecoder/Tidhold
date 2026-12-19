using AwesomeAssertions;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Making a public link in the explorer and opening it without an account.</summary>
public sealed class PublicLinkFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task CreateLink_WhenTheVisitorGivesThePassword_LetsThemDownloadTheFile()
    {
        var name = $"report-{Guid.NewGuid():N}"[..15] + ".txt";
        var files = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        await files.UploadAsync(name, [4, 2]);
        var url = await files.CreateLinkAsync(name, password: "long enough secret");
        await using var context = await fixture.Browser.NewContextAsync();
        var visitor = new PublicLinkPage(await context.NewPageAsync());

        await visitor.Page.GotoAsync(url);
        await Expect(visitor.Heading).ToHaveTextAsync("This link is protected");
        await visitor.UnlockAsync("long enough secret");
        await Expect(visitor.Heading).ToHaveTextAsync(name);

        (await visitor.DownloadAsync()).Should().Equal(4, 2);
    }

    [Fact]
    public async Task RevokeLink_WhenTheOwnerRevokesIt_StopsTheLinkAtOnce()
    {
        var name = $"notes-{Guid.NewGuid():N}"[..14] + ".txt";
        var page = await fixture.GetAdministratorPageAsync();
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.UploadAsync(name, [1]);
        var url = await files.CreateLinkAsync(name);
        await using var context = await fixture.Browser.NewContextAsync();
        var visitor = new PublicLinkPage(await context.NewPageAsync());

        await (await SharedPage.OpenAsync(page, fixture.BaseAddress)).RevokeLinkAsync(name);
        await visitor.Page.GotoAsync(url);

        await Expect(visitor.Heading).ToHaveTextAsync("This link does not work");
    }
}
