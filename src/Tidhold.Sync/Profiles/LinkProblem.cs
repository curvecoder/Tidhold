namespace Tidhold.Sync.Profiles;

/// <summary>Why a folder cannot be linked to an account.</summary>
internal enum LinkProblemKind
{
    ServerNotValid,
    ServerNotProtected,
    FolderMissing,
    FolderTooWide,
    FolderIsLink,
    FolderInsideAnother,
    FolderShared,
    AlreadyLinked,
    NotLinked,
    InUse,
    PasswordUnreadable,
    StateFolderNotValid,
    StateFolderNotEmpty,
    StateFolderSynchronised,
    StateFolderFixed,
    OtherSpace,
    RemoteFolderNotValid,
    RemoteFolderShared,
    RemoteFolderIsFile,
    FileNotValid,
    LastFolder,
    ShareNotFound,
}

/// <summary>A problem the window tells in the language of the user, and the command in English.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Subject">The address, the folder or the profile concerned.</param>
/// <param name="Other">The other folder concerned, or empty.</param>
internal sealed record LinkProblem(LinkProblemKind Kind, string Subject = "", string Other = "")
{
    public string Message => Kind switch
    {
        LinkProblemKind.ServerNotValid => $"{Subject} is not the address of a server.",
        LinkProblemKind.ServerNotProtected => "The address must begin with https://, so that nobody on the way can read the password and the files.",
        LinkProblemKind.FolderMissing => "Choose a folder.",
        LinkProblemKind.FolderTooWide => $"{Subject} is too wide. Choose a folder made for the synchronised files.",
        LinkProblemKind.FolderIsLink => $"{Subject} is a link. Choose the folder it leads to.",
        LinkProblemKind.FolderInsideAnother => $"{Subject} is inside {Other}, which is already synchronised.",
        LinkProblemKind.FolderShared => $"{Subject} shares files with {Other}, which is already synchronised.",
        LinkProblemKind.AlreadyLinked => $"The profile {Subject} is already linked. Run tidhold-sync disconnect first, or give another --name.",
        LinkProblemKind.NotLinked => $"The profile {Subject} is not linked. Run tidhold-sync connect first.",
        LinkProblemKind.StateFolderNotValid => "Give the full path of a folder.",
        LinkProblemKind.StateFolderNotEmpty => $"{Subject} is not empty. Choose an empty folder.",
        LinkProblemKind.StateFolderSynchronised => $"{Subject} is in {Other}, which is synchronised. Choose a folder outside it.",
        LinkProblemKind.StateFolderFixed => "An environment variable sets the working folder. Change it there.",
        LinkProblemKind.OtherSpace => "This app password does not open the same files as before. Create one for the same folder of Tidhold, or disconnect and connect again.",
        LinkProblemKind.RemoteFolderNotValid => $"{Subject} is not the name of a folder of Tidhold.",
        LinkProblemKind.RemoteFolderShared => $"{Subject} is already synchronised with {Other}.",
        LinkProblemKind.RemoteFolderIsFile => $"{Subject} is a file in Tidhold, not a folder.",
        LinkProblemKind.FileNotValid => $"{Subject} cannot be synchronised alone.",
        LinkProblemKind.LastFolder => $"{Subject} is the only folder left. Run tidhold-sync disconnect to stop synchronising.",
        LinkProblemKind.ShareNotFound => $"{Subject} is not shared with you. Run tidhold-sync shares to see what is.",
        LinkProblemKind.InUse => "This folder is already synchronised by another program. Stop it first.",
        _ => "The app password cannot be read. Run tidhold-sync disconnect, then connect again.",
    };
}
