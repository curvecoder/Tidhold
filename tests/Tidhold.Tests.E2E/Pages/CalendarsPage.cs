using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The screen of the calendars and address books of an account, opened from the side bar (ADR 0045, T41).</summary>
public sealed class CalendarsPage(IPage page) : BasePage(page)
{
    public static async Task<CalendarsPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/calendars").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Calendars and contacts", Level = 2 })).ToBeVisibleAsync();
        return new CalendarsPage(page);
    }

    /// <summary>The calendars and address books of the account, with the addresses to give apps (ADR 0045).</summary>
    public ILocator Calendars => Page.GetByTestId("calendars");

    /// <summary>The row of one calendar or address book the account owns, found by its exact name.</summary>
    public ILocator Collection(string name) =>
        Calendars.GetByTestId("collection").Filter(new LocatorFilterOptions
        {
            Has = Page.Locator($"span.name:text-is(\"{name}\")"),
        });

    /// <summary>Creates a calendar or an address book, whose kind is named as the list shows it, and waits until it is listed.</summary>
    public async Task CreateCollectionAsync(string kind, string name)
    {
        var form = Calendars.Locator("form").Filter(new LocatorFilterOptions { Has = Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create", Exact = true }) });
        await form.GetByLabel("Kind").SelectOptionAsync(new SelectOptionValue { Label = kind });
        await form.GetByLabel("Name").FillAsync(name);
        await form.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create", Exact = true }).ClickAsync();
        await Assertions.Expect(Collection(name)).ToBeVisibleAsync();
    }

    public async Task RenameCollectionAsync(string name, string newName)
    {
        var row = Collection(name);
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Rename" }).ClickAsync();
        await row.GetByLabel("Name").FillAsync(newName);
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save" }).ClickAsync();
        await Assertions.Expect(Collection(newName)).ToBeVisibleAsync();
    }

    /// <summary>The report of the last import, shown under the row of the calendar or address book it filled.</summary>
    public ILocator ImportReport => Calendars.GetByTestId("import-report");

    /// <summary>The objects of the last import that were refused, each with its name and reason.</summary>
    public ILocator ImportRefusals => ImportReport.GetByRole(AriaRole.List, new LocatorGetByRoleOptions { Name = "Items refused" }).GetByRole(AriaRole.Listitem);

    /// <summary>Imports a file into a collection the account owns, through the file picker its Import button opens, and waits for the report.</summary>
    public async Task ImportAsync(string name, string fileName, string content)
    {
        var import = Collection(name).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Import", Exact = true });
        var chooser = await Page.RunAndWaitForFileChooserAsync(() => import.ClickAsync());
        await chooser.SetFilesAsync(new FilePayload { Name = fileName, MimeType = "application/octet-stream", Buffer = System.Text.Encoding.UTF8.GetBytes(content) });
        await Assertions.Expect(ImportReport).ToBeVisibleAsync();
    }

    /// <summary>Deletes a collection and answers the question the screen asks first.</summary>
    public async Task DeleteCollectionAsync(string name)
    {
        await Collection(name).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete" }).ClickAsync();
        await ConfirmAsync("Delete");
        await Assertions.Expect(Collection(name)).ToHaveCountAsync(0);
    }
}
