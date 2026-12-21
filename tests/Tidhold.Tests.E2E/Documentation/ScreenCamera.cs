using Microsoft.Playwright;
using NetVips;

namespace Tidhold.Tests.E2E.Documentation;

/// <summary>
/// Saves the screenshots of the documentation: the screen as it is, then the same screen with numbered markers next to the
/// elements a page of the user guide explains. The markers are drawn by a script put in the page for the capture only, so
/// the interface code knows nothing of them.
/// </summary>
internal sealed class ScreenCamera(string language)
{
    private const string OverlayId = "documentation-markers";

    // Draws a ring around each element and a numbered disc on its left, or on its right at the edge of the screen. A modal dialog is in the browser's top
    // layer, above anything the page adds to its body, so the markers go into the open dialog when there is one.
    private const string DrawMarkers =
        """
        ([boxes, onDocument]) => {
          const dialogs = [...document.querySelectorAll('dialog[open]')]
          const host = onDocument || dialogs.length === 0 ? document.body : dialogs[dialogs.length - 1]
          const layer = document.createElement('div')
          layer.id = 'documentation-markers'
          layer.style.cssText = `position:${onDocument ? 'absolute' : 'fixed'};left:0;top:0;width:0;height:0;z-index:2147483647;pointer-events:none`
          const width = onDocument ? document.documentElement.scrollWidth : window.innerWidth
          const offsetX = onDocument ? window.scrollX : 0
          const offsetY = onDocument ? window.scrollY : 0
          boxes.forEach(([x, y, w, h], index) => {
            const ring = document.createElement('div')
            ring.style.cssText = `position:absolute;left:${x + offsetX - 3}px;top:${y + offsetY - 3}px;width:${w + 6}px;height:${h + 6}px;`
              + 'box-sizing:border-box;border:2px solid #d9480f;border-radius:7px'
            const disc = document.createElement('div')
            const beside = x + offsetX - 30 >= 2 ? x + offsetX - 30 : Math.min(x + offsetX + w + 6, width - 26)
            const left = Math.max(beside, 2)
            const top = Math.max(y + offsetY + Math.min(h / 2, 16) - 12, 2)
            disc.style.cssText = `position:absolute;left:${left}px;top:${top}px;width:24px;height:24px;border-radius:50%;`
              + 'background:#d9480f;color:#fff;font:700 13px/24px system-ui,sans-serif;text-align:center;'
              + 'box-shadow:0 0 0 2px #fff,0 1px 4px rgb(0 0 0 / 35%)'
            disc.textContent = String(index + 1)
            layer.append(ring, disc)
          })
          host.append(layer)
        }
        """;

    // The test server keeps its data in the temporary folder of the machine that runs it, whose path names the person
    // signed in to that machine. The guide shows the paths of a Linux server instead.
    private const string MaskLocalPaths =
        """
        () => {
          const rules = [[/[A-Za-z]:\\[^\s,()]*?tidhold-doc-usb-[^\\\s,()]+/g, '/mnt/usb/tidhold'], [/[A-Za-z]:\\[^\s,()]*?tidhold-e2e-[^\\\s,()]+/g, '/var/lib/tidhold']]
          const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
          for (let node = walker.nextNode(); node !== null; node = walker.nextNode()) {
            const text = rules.reduce((value, [pattern, path]) => value.replace(pattern, path), node.nodeValue)
            if (text !== node.nodeValue) {
              node.nodeValue = text.replaceAll('\\', '/')
            }
          }
        }
        """;

    public static string ImagesFolder => Path.Combine(ScreenTexts.RepositoryRoot, "docs", "images", "screens");

    /// <summary>
    /// Saves <c>name.language.png</c>, then <c>name-annotated.language.png</c> with a numbered marker for each element of
    /// <paramref name="markers"/>, in that order. <paramref name="fullPage"/> captures the whole height of a long page.
    /// </summary>
    public async Task CaptureAsync(IPage page, string name, IReadOnlyList<ILocator> markers, bool fullPage = false)
    {
        foreach (var marker in markers)
        {
            await Assertions.Expect(marker).ToBeVisibleAsync();
        }

        await page.Mouse.MoveAsync(0, 0);
        await page.EvaluateAsync(MaskLocalPaths);
        // The interface keeps a connection open for live updates, so the network never goes idle: the capture waits for the
        // fonts and the pictures instead, then for the end of the short transitions of the panels.
        await page.EvaluateAsync("() => document.fonts.ready.then(() => true)");
        await page.WaitForFunctionAsync("() => [...document.images].every(image => image.complete)");
        await page.WaitForTimeoutAsync(300);
        await SaveAsync(page, $"{name}.{language}.png", fullPage);

        var boxes = new List<float[]>();
        foreach (var marker in markers)
        {
            var box = await marker.BoundingBoxAsync() ?? throw new InvalidOperationException($"A marker of {name} has no position on the screen.");
            boxes.Add([box.X, box.Y, box.Width, box.Height]);
        }

        await page.EvaluateAsync(DrawMarkers, new object[] { boxes, fullPage });
        await SaveAsync(page, $"{name}-annotated.{language}.png", fullPage);
        await page.EvaluateAsync($"() => document.getElementById('{OverlayId}')?.remove()");
    }

    // A screenshot of the interface has few colours: a palette of 256 makes the file several times smaller, and the
    // repository keeps every image of the guide.
    private static async Task SaveAsync(IPage page, string fileName, bool fullPage)
    {
        var png = await page.ScreenshotAsync(new PageScreenshotOptions { FullPage = fullPage, Animations = ScreenshotAnimations.Disabled, Caret = ScreenshotCaret.Hide });
        Directory.CreateDirectory(ImagesFolder);
        using var image = Image.NewFromBuffer(png);
        image.WriteToFile(Path.Combine(ImagesFolder, fileName), new VOption { { "compression", 9 }, { "palette", true } });
    }
}
