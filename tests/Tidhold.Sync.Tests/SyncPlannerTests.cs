using AwesomeAssertions;
using Tidhold.Sync.Planning;
using Xunit;

namespace Tidhold.Sync.Tests;

public sealed class SyncPlannerTests
{
    // Each side: "-" absent, "=" as agreed, "!" changed since, "d" a folder, "?" unknown.
    [Theory]
    [InlineData("=", "=", null)]
    [InlineData("!", "=", nameof(SyncAction.Upload))]
    [InlineData("=", "!", nameof(SyncAction.Download))]
    [InlineData("!", "!", nameof(SyncAction.Reconcile))]
    [InlineData("-", "=", nameof(SyncAction.DeleteRemote))]
    [InlineData("=", "-", nameof(SyncAction.DeleteLocal))]
    [InlineData("-", "!", nameof(SyncAction.Download))]
    [InlineData("!", "-", nameof(SyncAction.Upload))]
    [InlineData("-", "-", nameof(SyncAction.Forget))]
    [InlineData("d", "=", nameof(SyncAction.SetLocalAside))]
    [InlineData("=", "d", nameof(SyncAction.SetLocalAside))]
    [InlineData("?", "-", null)]
    [InlineData("-", "?", null)]
    [InlineData("?", "!", null)]
    public void Plan_OfAFileBothSidesKnew_FollowsTheSideThatChanged(string local, string remote, string? expected)
    {
        var plan = SyncPlanner.Plan(Snapshot(local, remote, agreed: new AgreedEntry(EntryKind.File, "s1", "t1")));

        plan.Select(operation => operation.Action.ToString()).SingleOrDefault().Should().Be(expected);
    }

    [Theory]
    [InlineData("!", "-", nameof(SyncAction.Upload))]
    [InlineData("-", "!", nameof(SyncAction.Download))]
    [InlineData("!", "!", nameof(SyncAction.Reconcile))]
    [InlineData("d", "-", nameof(SyncAction.CreateRemoteFolder))]
    [InlineData("-", "d", nameof(SyncAction.CreateLocalFolder))]
    [InlineData("d", "d", nameof(SyncAction.Agree))]
    public void Plan_OfAnEntryNeverAgreedOn_NeverDeletes(string local, string remote, string expected) =>
        SyncPlanner.Plan(Snapshot(local, remote, agreed: null)).Select(operation => operation.Action.ToString()).Should().Equal(expected);

    [Fact]
    public void Plan_WhenAbsencesProveNothing_BringsBackInsteadOfDeleting()
    {
        var agreed = new AgreedEntry(EntryKind.File, "s1", "t1");

        SyncPlanner.Plan(Snapshot("=", "-", agreed) with { MayDeleteLocal = false }).Single().Action.Should().Be(SyncAction.Upload);
        SyncPlanner.Plan(Snapshot("-", "=", agreed) with { MayDeleteRemote = false }).Single().Action.Should().Be(SyncAction.Download);
    }

    [Fact]
    public void Plan_WhenADeletedFolderHoldsANewFile_KeepsTheFolder()
    {
        var plan = SyncPlanner.Plan(new SyncSnapshot(
            Map(("f", new LocalEntry(EntryKind.Folder)), ("f/old", new LocalEntry(EntryKind.File, "s1")), ("f/new", new LocalEntry(EntryKind.File, "s2"))),
            Map<RemoteEntry>(),
            Map(("f", new AgreedEntry(EntryKind.Folder)), ("f/old", new AgreedEntry(EntryKind.File, "s1", "t1")))));

        plan.Select(operation => (operation.Action, operation.Path)).Should().Equal(
            (SyncAction.CreateRemoteFolder, "f"), (SyncAction.Upload, "f/new"), (SyncAction.DeleteLocal, "f/old"));
    }

    [Fact]
    public void Plan_WhenAFolderHoldsAnUnknownEntry_DoesNotDeleteTheFolder()
    {
        var plan = SyncPlanner.Plan(new SyncSnapshot(
            Map(("f", new LocalEntry(EntryKind.Folder)), ("f/link", new LocalEntry(EntryKind.Unavailable))),
            Map<RemoteEntry>(),
            Map(("f", new AgreedEntry(EntryKind.Folder)))));

        plan.Should().NotContain(operation => SyncPlanner.IsDeletion(operation));
    }

    [Fact]
    public void Plan_WhenAWholeFolderWasDeleted_DeletesWhatItHoldsFirst()
    {
        var plan = SyncPlanner.Plan(new SyncSnapshot(
            Map<LocalEntry>(),
            Map(("f", new RemoteEntry(EntryKind.Folder)), ("f/g", new RemoteEntry(EntryKind.Folder)), ("f/g/a", new RemoteEntry(EntryKind.File, "t1"))),
            Map(("f", new AgreedEntry(EntryKind.Folder)), ("f/g", new AgreedEntry(EntryKind.Folder)), ("f/g/a", new AgreedEntry(EntryKind.File, "s1", "t1")))));

        plan.Select(operation => (operation.Action, operation.Path)).Should().Equal(
            (SyncAction.DeleteRemote, "f/g/a"), (SyncAction.DeleteRemote, "f/g"), (SyncAction.DeleteRemote, "f"));
    }

    [Theory]
    [InlineData(2, 3, false)]
    [InlineData(10, 100, false)]
    [InlineData(60, 100, true)]
    [InlineData(500, 100000, false)]
    [InlineData(501, 100000, true)]
    public void Guard_WhenARoundDeletesTooMuch_StopsIt(int deletions, int known, bool expected)
    {
        var operations = Enumerable.Range(0, deletions).Select(number => new SyncOperation(SyncAction.DeleteLocal, $"f{number}")).ToList();

        new DeletionGuard(MaximumDeletions: 500, MaximumDeletedPercent: 50, MinimumForPercent: 10).Stops(operations, known, agreedFiles: known).Should().Be(expected);
    }

    private static SyncSnapshot Snapshot(string local, string remote, AgreedEntry? agreed) => new(
        Map(("a", new LocalEntry(KindOf(local), Is(local, "=") ? "s1" : "s2"))),
        Map(("a", new RemoteEntry(KindOf(remote), Is(remote, "=") ? "t1" : "t2"))),
        agreed is null ? Map<AgreedEntry>() : Map(("a", agreed)));

    private static EntryKind KindOf(string state) => state switch
    {
        "-" => EntryKind.Missing,
        "d" => EntryKind.Folder,
        "?" => EntryKind.Unavailable,
        _ => EntryKind.File,
    };

    private static bool Is(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);

    private static Dictionary<string, T> Map<T>(params (string Path, T Entry)[] entries) => entries.ToDictionary(entry => entry.Path, entry => entry.Entry, StringComparer.Ordinal);
}
