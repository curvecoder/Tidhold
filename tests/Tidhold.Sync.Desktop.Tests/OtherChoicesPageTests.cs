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

        (row.Text, row.OnlyThere, row.HasHere).Should().Be(("Exclusions differ from LAPTOP", "Only on LAPTOP: 1 file or folder and 1 filter", false), "Archives is left out here already");
        editor.Others.Should().ContainSingle().Which.Text.Should().Be("Same exclusions as LAPTOP");
        editor.Filters.Rows.Should().Contain(filter => filter.Pattern == "*.tmp");
        host.LeftOut.Should().Equal("Cache");
        host.Decision.Should().Be(new ChoicesDecision(SampleHost.Now, HasSame: true), "both are saved at once");
        host.KeptChoices.Should().BeNull();
    });

    [Fact]
    public Task Editor_WhenBothLeaveOutTheSame_SaysSoWithTheDateOfTheOtherList() => InEnglishAsync(() =>
    {
        var editor = EditorOf(new SampleHost { Choices = [Laptop with { Excluded = ["archives"], Filters = [], SeenAt = SampleHost.Now }] });

        var row = editor.Others.Should().ContainSingle().Subject;

        (row.Text, row.IsSame, row.HasThere, row.HasHere).Should().Be(("Same exclusions as LAPTOP", true, false, false));
        row.Seen.Should().StartWith("LAPTOP confirmed its list on ").And.Contain("2026");
    });

    // Told one way only, the user took the lists for the same.
    [Fact]
    public Task Editor_WhenOnlyThisComputerLeavesSomethingOut_TellsItToo() => InEnglishAsync(() =>
    {
        var editor = EditorOf(new SampleHost { Choices = [Laptop with { Excluded = [], Filters = [] }] });

        var row = editor.Others.Should().ContainSingle().Subject;

        (row.IsSame, row.HasThere, row.OnlyHere, row.NamesHere).Should().Be((false, false, "Only on this computer: 1 file or folder", "Archives"));
    });

    [Fact]
    public Task Editor_WhenTheUserChangesTheLists_ComparesThemAgain() => InEnglishAsync(() =>
    {
        var editor = EditorOf(new SampleHost { Choices = [Laptop with { Excluded = ["Archives"], Filters = [] }] });
        var before = editor.Others.Select(row => row.IsSame).ToList();

        editor.Filters.Text = "*.bak";
        editor.Filters.AddCommand.Execute(null);

        before.Should().Equal(true);
        editor.Others.Should().ContainSingle().Which.NamesHere.Should().Be("*.bak (file filter)");
    });

    [Fact]
    public Task Editor_WhenThereAreManyNames_ShowsThemAllOnDemand() => InEnglishAsync(() =>
    {
        var editor = EditorOf(new SampleHost { Choices = [Laptop with { Excluded = ["a", "b", "c", "d", "e", "last"] }] });
        var row = editor.Others.Should().ContainSingle().Subject;
        var closed = row.NamesThere;

        row.OpenCommand.Execute(null);

        row.CanOpen.Should().BeTrue();
        closed.Should().Be("*.tmp (file filter), a, b, c, d, …");
        row.NamesThere.Should().EndWith("last");
    });

    [Fact]
    public Task Editor_WhenTheServerCannotTell_DoesNotLookLikeTheSame() => InEnglishAsync(() =>
    {
        var editor = EditorOf(new SampleHost { HasNoChoices = true });

        editor.HasOthers.Should().BeFalse();
        editor.OthersNotice.Should().StartWith("The lists cannot be compared now");
        editor.HasOwnList.Should().BeFalse();
    });

    [Theory]
    [InlineData("Archives", "Tidhold has the list of this computer, confirmed on ")]
    [InlineData("Older", "Tidhold does not have the list of this computer yet.")]
    public Task Editor_WhenTheServerHasAListOfThisComputer_TellsWhetherItIsTheSavedOne(string excluded, string expected) => InEnglishAsync(() =>
    {
        var own = Guid.NewGuid();
        var host = new SampleHost { Choices = [Laptop with { Id = own, Excluded = [excluded], Filters = [], SeenAt = SampleHost.Now }] };
        host = new SampleHost { Choices = host.Choices, Profile = host.Profile is { } profile ? profile with { ChoicesId = own } : null };

        var editor = EditorOf(host);

        editor.OwnList.Should().StartWith(expected);
        editor.OthersNotice.Should().Be("No other computer has given its list for this folder.");
    });

    // Otherwise the exclusions of one folder go with another one, which has nothing of them.
    [Fact]
    public Task Editor_WhenAnotherFolderOfTidholdIsChosenAfterTakingAList_ForgetsThatList() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var editor = new FolderEditorViewModel(host, host, null, SampleHost.Home("Music"), [], () => { });
        editor.ReadAsync().IsCompletedSuccessfully.Should().BeTrue();
        editor.RemoteFolder = "Photos";
        editor.Filters.Text = "*.bak";
        editor.Filters.AddCommand.Execute(null);
        editor.TakeOthersCommand.Execute(editor.Others.Should().ContainSingle().Subject);

        editor.RemoteFolder = "Music";

        editor.Filters.Rows.Select(row => row.Pattern).Should().Equal(["*.bak"], "only what was typed stays");
        editor.SaveCommand.Execute(null);
        (host.Linked?.Excluded ?? ["nothing was added"]).Should().BeEmpty();
    });

    [Fact]
    public Task Editor_WhenALinkedFolderGetsAnotherFolderOfTidhold_ForgetsTheListTakenForTheFormer() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var editor = new FolderEditorViewModel(host, host, host.Links[0], host.Links[0].Profile.Folder, [], () => { });
        editor.ReadAsync().IsCompletedSuccessfully.Should().BeTrue();
        editor.TakeOthersCommand.Execute(editor.Others.Should().ContainSingle().Subject);

        editor.RemoteFolder = "Music";

        editor.Filters.Rows.Should().NotContain(row => row.Pattern == "*.tmp");
    });

    [Fact]
    public Task Editor_WhenAnotherSourceIsChosenAfterTakingAList_ForgetsThatList() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var editor = new FolderEditorViewModel(host, host, null, SampleHost.Home("Music"), [], () => { });
        editor.ReadAsync().IsCompletedSuccessfully.Should().BeTrue();
        editor.ChosenSource = editor.Sources[1];
        editor.TakeOthersCommand.Execute(editor.Others.Should().ContainSingle().Subject);

        editor.ChosenSource = editor.Sources[2];

        editor.Filters.Rows.Should().NotContain(row => row.Pattern == "*.tmp");
    });

    // They are about the folder of Tidhold: where it goes on the computer changes nothing.
    [Fact]
    public Task Editor_WhenTheFolderOfTheComputerIsChosenAfterTakingAList_KeepsThatList() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var editor = new FolderEditorViewModel(host, host, null, SampleHost.Home("Music"), [], () => { });
        editor.ReadAsync().IsCompletedSuccessfully.Should().BeTrue();
        editor.RemoteFolder = "Photos";
        editor.TakeOthersCommand.Execute(editor.Others.Should().ContainSingle().Subject);

        editor.Folder = SampleHost.Home("Pictures");
        editor.SaveCommand.Execute(null);

        (host.Linked?.Excluded).Should().BeEquivalentTo("Archives", "Cache");
    });

    [Fact]
    public Task Editor_WhenTheNameIsTypedInAnotherCase_AsksForTheFolderTidholdHas() => InEnglishAsync(() =>
    {
        var host = new SampleHost { Choices = [Laptop] };
        var editor = new FolderEditorViewModel(host, host, null, SampleHost.Home("Music"), [], () => { });
        editor.ReadAsync().IsCompletedSuccessfully.Should().BeTrue();

        editor.RemoteFolder = "photos";

        host.AskedChoices.Should().Be("Photos");
    });

    [Fact]
    public Task Editor_WhenTheMainFolderHasFilters_SaysWhereThoseOfANewFolderComeFrom() => InEnglishAsync(() =>
    {
        var host = new SampleHost();
        host = new SampleHost { Profile = host.Profile is { } profile ? profile with { Filters = [new ExclusionFilter(IsFolder: true, "bin*")] } : null };

        new FolderEditorViewModel(host, host, null, SampleHost.Home("Music"), [], () => { }).Filters.IsProposed.Should().BeTrue();
        new FolderEditorViewModel(host, host, host.Links[0], host.Links[0].Profile.Folder, [], () => { }).Filters.IsProposed.Should().BeFalse();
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

    private static FolderEditorViewModel EditorOf(SampleHost host)
    {
        var editor = new FolderEditorViewModel(host, host, host.Links[0], host.Links[0].Profile.Folder, [], () => { });
        editor.ReadAsync().IsCompletedSuccessfully.Should().BeTrue();
        return editor;
    }

    private static Task InEnglishAsync(Action action) => WithoutScreen.RunAsync(() =>
    {
        ((App)(Application.Current ?? throw new InvalidOperationException("The session starts the application."))).ShowIn(CultureInfo.GetCultureInfo("en"));
        action();
    });
}
