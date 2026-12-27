using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public abstract class BasePage(IPage page)
{
    public IPage Page { get; } = page ?? throw new ArgumentNullException(nameof(page));

    /// <summary>What a screen says to a screen reader while it deletes something, and where the focus waits meanwhile.</summary>
    public ILocator Announcement => Page.GetByTestId("deletion-status");

    /// <summary>The question the app asks in its own dialog before it removes or cuts something.</summary>
    public ILocator Confirmation => Page.GetByRole(AriaRole.Alertdialog);

    /// <summary>Clicks <paramref name="button"/> in the open question, without waiting for it to close.</summary>
    public Task AnswerConfirmationAsync(string button) =>
        Confirmation.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button, Exact = true }).ClickAsync();

    /// <summary>Answers the open question with <paramref name="button"/> and waits until the dialog has closed.</summary>
    public async Task ConfirmAsync(string button)
    {
        await AnswerConfirmationAsync(button);
        await Assertions.Expect(Confirmation).ToHaveCountAsync(0);
    }
}
