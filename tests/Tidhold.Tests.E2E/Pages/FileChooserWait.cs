using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>Waits for the file picker an action opens, without the race of <see cref="IPage.RunAndWaitForFileChooserAsync"/>.</summary>
internal static class FileChooserWait
{
    /// <summary>
    /// Playwright turns the interception of file pickers on with a message it does not wait for. An action that follows at
    /// once, such as a key press, can reach the browser first: Chromium then opens its own dialog and the wait times out,
    /// which happened under the load of a full run. A round trip to the page between the two lets the interception arrive
    /// first, since the browser handles the commands of a page in order.
    /// </summary>
    public static async Task<IFileChooser> ChooseFilesAfterAsync(this IPage page, Func<Task> action)
    {
        var waiting = page.WaitForFileChooserAsync();
        await page.EvaluateAsync("() => 0");
        await action();
        return await waiting;
    }
}
