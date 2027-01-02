using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Shell;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>The list of the last changes, drawn at the width of a small window.</summary>
public sealed class RecentChangesViewTests
{
    private const string LongName = "Accounts of the family and of the house for the whole year (conflict LAPTOP 2027-01-02 13-25-41).xlsx";

    [Theory]
    [InlineData(LongName)]
    [InlineData("Archives/2026/" + LongName)]
    public Task Changes_WhenANameIsLong_EndsBeforeWhatWasDone(string path) => WithoutScreen.RunAsync(() =>
    {
        var window = Open(path);

        var (name, tag, change) = (Find(window, LongName), Find(window, "xlsx"), Find(window, "Sent"));

        name.Right.Should().BeLessThanOrEqualTo(tag.Left, "the extension stays readable");
        tag.Right.Should().BeLessThanOrEqualTo(change.Left, "a name over the next column cannot be read");
        name.Width.Should().BeGreaterThan(100);
        window.GetVisualDescendants().OfType<DockPanel>().Select(ToolTip.GetTip).Should().Contain(path, "the whole path is told somewhere");
        window.Close();
    });

    [Fact]
    public Task Changes_WhenANameIsShort_KeepsItsExtensionAndFolderNextToIt() => WithoutScreen.RunAsync(() =>
    {
        var window = Open("Archives/2026/Plan.pdf");

        var (name, tag, folder) = (Find(window, "Plan.pdf"), Find(window, "pdf"), Find(window, "Archives/2026"));

        (tag.Left - name.Right).Should().BeInRange(0, 24);
        (folder.Left - tag.Right).Should().BeInRange(0, 24);
        window.Close();
    });

    private static MainWindow Open(string path)
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en-US"));
        var host = new SampleHost { Changes = [new SyncChange(SyncAction.Upload, path, string.Empty, TimeProvider.System.GetUtcNow())] };
        var window = new MainWindow { DataContext = new ShellViewModel(host, new SampleHost(), new SampleHost(), TimeProvider.System), Width = 1040, Height = 700 };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    // Where a text stands in the window.
    private static Rect Find(MainWindow window, string text)
    {
        var block = window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.IsEffectivelyVisible && string.Equals(block.Text, text, StringComparison.Ordinal));
        var start = block.TranslatePoint(default, window) ?? throw new InvalidOperationException("The text is in the window.");
        return new Rect(start, block.Bounds.Size);
    }
}
