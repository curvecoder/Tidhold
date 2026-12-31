using System.Globalization;
using Avalonia;
using AwesomeAssertions;
using Tidhold.Sync.Desktop.Design;
using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Features.SignIn;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Tests;

/// <summary>The exclusions of the other computers in the pages (ADR 0080).</summary>
public sealed class OtherChoicesPageTests
{
    private static readonly ComputerChoices Laptop = new(Guid.NewGuid(), "LAPTOP", IsCommon: false, SampleHost.Now, ["Archives", "Cache"], [new ExclusionFilter(IsFolder: false, "*.tmp")]);

    [Fact]
    public Task SignIn_WhenAnotherComputerHasExclusions_ShowsThemBeforeItConnects() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var page = new SignInViewModel(host, host) { Server = "cloud.example.org", UserName = "camille", Password = "a", Folder = "D:/Files" };

        page.ConnectCommand.Execute(null);
        var before = host.Taken;
        page.ConnectCommand.Execute(null);

        before.Should().BeNull("the user has not chosen yet");
        page.Others.Should().ContainSingle().Which.Text.Should().Be("LAPTOP also leaves out 2 files or folders and 1 filter.");
        host.Taken.Should().Equal(Laptop);
    });

    [Fact]
    public Task SignIn_WhenTheUserUnticksThem_ConnectsWithoutThem() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var page = new SignInViewModel(host, host) { Server = "cloud.example.org", UserName = "camille", Password = "a", Folder = "D:/Files" };

        page.ConnectCommand.Execute(null);
        page.Others[0].IsTaken = false;
        page.ConnectCommand.Execute(null);

        host.Taken.Should().BeEmpty();
    });

    [Fact]
    public Task Editor_WhenTheUserTakesThem_ShowsThemInTheListsAndSavesThem() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var editor = new FolderEditorViewModel(host, host, host.Links[0], host.Links[0].Profile.Folder, [], () => { });
        editor.ReadAsync().IsCompletedSuccessfully.Should().BeTrue();

        var row = editor.Others.Should().ContainSingle().Subject;
        editor.TakeOthersCommand.Execute(row);
        editor.HasSameChoices = true;
        editor.SaveCommand.Execute(null);

        row.Text.Should().Be("LAPTOP also leaves out 1 file or folder and 1 filter.", "Archives is left out here already");
        editor.HasOthers.Should().BeFalse();
        editor.Filters.Rows.Should().Contain(filter => filter.Pattern == "*.tmp");
        host.LeftOut.Should().Equal("Cache");
        host.Decision.Should().Be(new ChoicesDecision(SampleHost.Now, HasSame: true), "both are saved at once");
        host.KeptChoices.Should().BeNull();
    });

    [Fact]
    public Task Folders_WhenAnotherComputerChangedItsExclusions_TellsItUntilIgnored() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var page = new FoldersViewModel(host, host);

        page.IgnoreOfferCommand.Execute(null);

        page.HasOffer.Should().BeTrue();
        page.OfferText.Should().EndWith(": LAPTOP also leaves out 2 files or folders and 1 filter.");
        host.KeptChoices.Should().Be((host.Links[0].Name, SampleHost.Now, (bool?)null));
        page.SeeOfferCommand.Execute(null);
        page.Editor.Should().NotBeNull();
    });

    private static Task InEnglishAsync(Action action) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en"));
        action();
    });
}
