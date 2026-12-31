using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Texts;

/// <summary>The state of a linked folder in the words of the interface.</summary>
/// <param name="Text">What it is.</param>
/// <param name="Detail">What to do about it, or empty.</param>
/// <param name="Icon">Icon of the state.</param>
/// <param name="IsTrouble">Whether the synchronisation does not work.</param>
internal sealed record LinkState(string Text, string Detail, IconKind Icon, bool IsTrouble)
{
    public static LinkState Of(ISyncLink link)
    {
        if (link.Problem is { } problem)
        {
            return new LinkState(UserText.Of("state.stopped"), ProblemText.Of(problem), IconKind.Close, IsTrouble: true);
        }

        if (link.Failure is { } failure)
        {
            return new LinkState(UserText.Of("state.stopped"), failure, IconKind.Close, IsTrouble: true);
        }

        if (link.IsPaused)
        {
            return new LinkState(UserText.Of("state.paused"), UserText.Of("state.pausedDetail"), IconKind.Pause, IsTrouble: false);
        }

        return link.Status?.State switch
        {
            SyncState.UpToDate => new LinkState(UserText.Of("state.upToDate"), string.Empty, IconKind.Check, IsTrouble: false),
            SyncState.HasProblems => new LinkState(UserText.Of("state.restUpToDate"), string.Empty, IconKind.Check, IsTrouble: false),
            SyncState.NeedsAgreement when link.Answering is null => new LinkState(UserText.Of("state.needsAgreement"), string.Empty, IconKind.Pause, IsTrouble: false),
            SyncState.Offline => new LinkState(UserText.Of("state.offline"), UserText.Of("state.offlineDetail"), IconKind.RefreshCw, IsTrouble: true),
            SyncState.SignInRefused => new LinkState(UserText.Of("state.signInRefused"), UserText.Of("state.signInRefusedDetail"), IconKind.Close, IsTrouble: true),
            SyncState.FolderUnavailable => new LinkState(UserText.Of("state.folderUnavailable"), UserText.Of("state.folderUnavailableDetail"), IconKind.Close, IsTrouble: true),
            SyncState.FolderOfAnother => new LinkState(UserText.Of("state.folderOfAnother"), UserText.Of("state.folderOfAnotherDetail"), IconKind.Close, IsTrouble: true),
            SyncState.FolderGone => new LinkState(UserText.Of("state.folderGone"), UserText.Of("state.folderGoneDetail"), IconKind.Close, IsTrouble: true),
            SyncState.ShareGone => new LinkState(UserText.Of("state.shareGone"), UserText.Of("state.shareGoneDetail"), IconKind.Close, IsTrouble: true),
            _ => new LinkState(UserText.Of("state.comparing"), string.Empty, IconKind.RefreshCw, IsTrouble: false),
        };
    }
}
