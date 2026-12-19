using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public abstract class BasePage(IPage page)
{
    public IPage Page { get; } = page ?? throw new ArgumentNullException(nameof(page));
}
