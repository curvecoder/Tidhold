using Tidhold.Sync.Desktop.Features.Folders;
using Tidhold.Sync.Desktop.Features.Overview;
using Tidhold.Sync.Desktop.Features.Review;
using Tidhold.Sync.Desktop.Features.Settings;
using Tidhold.Sync.Desktop.Features.SignIn;
using Tidhold.Sync.Desktop.Shell;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Design;

/// <summary>What the views show in the previewer of Visual Studio and in the screenshots.</summary>
public static class SampleData
{
    private const long Megabyte = 1024 * 1024;

    private static readonly SampleHost Usual = new();
    private static readonly SampleHost Several = new() { Added = SampleHost.SeveralFolders };
    private static readonly SampleClock Clock = new();

    public static OverviewViewModel Overview => new(Usual, Usual, Clock, () => { });

    public static ReviewViewModel Review => new(Usual, Usual);

    public static FoldersViewModel Folders => new(Several, Several);

    /// <summary>A linked folder being changed, with a part of it left out.</summary>
    public static FolderEditorViewModel FolderEditor
    {
        get
        {
            var link = Several.Links[1];
            var editor = new FolderEditorViewModel(Several, Several, link, link.Profile.Folder, [], () => { });
            _ = editor.ReadAsync();
            return editor;
        }
    }

    public static LeftoverViewModel Leftover => new(Usual, SyncProfile.DefaultName, new LeftOutEntries([], 1240, 3), _ => { });

    public static SettingsViewModel Settings => new(Usual, Usual, Usual);

    public static SignInViewModel SignIn => new(Usual, Usual) { Server = "cloud.example.org", UserName = "camille", Folder = SampleHost.Home("Tidhold") };

    public static ShellViewModel Shell => ShellOf(Usual);

    /// <summary>The first page in the middle of a synchronisation, with a large file on its way.</summary>
    public static ShellViewModel MovingShell => ShellOf(new SampleHost
    {
        Status = new SyncStatus(SyncState.Working, [], LastSuccess: SampleHost.Now),
        Progress = new SyncProgress(
            128, 2340, 1229 * Megabyte, 8704 * Megabyte, "Vacances/Film de la plage.mp4", IsUpload: true, 310 * Megabyte, 742 * Megabyte, 24 * Megabyte, new TimeSpan(0, 6, 0)),
    });

    /// <summary>Several folders synchronised at the same time.</summary>
    public static ShellViewModel SeveralMovingShell => ShellOf(new SampleHost { HasMainFolder = false, Added = SampleHost.SeveralMoving });

    /// <summary>The first page without its list of recent changes.</summary>
    public static ShellViewModel ShortShell => ShellOf(new SampleHost { Settings = new SyncSettings { ShowRecentChanges = false } });

    /// <summary>The first page while both sides are compared.</summary>
    public static ShellViewModel ComparingShell => ShellOf(new SampleHost { Status = new SyncStatus(SyncState.Working, [], LastSuccess: SampleHost.Now) });

    /// <summary>The first page while the server asks to wait, in the middle of many small files.</summary>
    public static ShellViewModel LimitedShell => ShellOf(new SampleHost
    {
        Status = new SyncStatus(SyncState.Working, [], LastSuccess: SampleHost.Now),
        WaitsUntil = SampleHost.Now.AddMinutes(1),
        Progress = new SyncProgress(3120, 11757, 96 * Megabyte, 640 * Megabyte, string.Empty, IsUpload: true, 0, 0, 0, Remaining: null),
    });

    /// <summary>The first page when the server does not answer.</summary>
    public static ShellViewModel OfflineShell => ShellOf(new SampleHost { Status = new SyncStatus(SyncState.Offline, []) });

    /// <summary>When a new version waits.</summary>
    public static ShellViewModel UpdateShell => ShellOf(new SampleHost { ReadyVersion = "1.1.0" });

    /// <summary>With several linked folders.</summary>
    public static ShellViewModel SeveralShell => ShellOf(Several);

    /// <summary>When a folder of many files is gone from Tidhold.</summary>
    public static ShellViewModel DeletionsShell => ShellOf(new SampleHost
    {
        Status = new SyncStatus(SyncState.NeedsAgreement, [], 612, SampleHost.Now) { Pending = new PendingDeletions(612, 612, ["Archives/2024", "Archives/2025"], CanLeaveOut: true) },
    });

    /// <summary>When a program changed many files of a protected folder.</summary>
    public static ShellViewModel ProtectedShell => ShellOf(new SampleHost
    {
        Status = new SyncStatus(SyncState.NeedsAgreement, [], 742, SampleHost.Now) { Pending = new PendingDeletions(742, 0, ["Photos/2024", "Photos/2025"], CanLeaveOut: true) { Kind = PendingKind.Protected } },
    });

    /// <summary>When files of a few folders are left alone.</summary>
    public static ShellViewModel ProblemsShell => ShellOf(new SampleHost
    {
        Status = new SyncStatus(
            SyncState.HasProblems,
            [
                .. new[] { "Affiche", "Dossier partagé", "Musique" }.Select(name => new SyncProblem($"Projets/Site du club/build/{name}", string.Empty, SyncProblemKind.Link)),
                .. new[] { "journal.log", "session.lock" }.Select(name => new SyncProblem($"Projets/Comptabilité/en cours/{name}", string.Empty, SyncProblemKind.DiskRefuses)),
                new SyncProblem("Photos/2026/\u00c9toile\u0086 filante.jpg", string.Empty, SyncProblemKind.Name),
            ],
            LastSuccess: SampleHost.Now),
    });

    /// <summary>While the deletions the user agreed to are made.</summary>
    public static ShellViewModel DeletingShell
    {
        get
        {
            var answer = new DeletionAnswer(DeletionChoice.DeleteToo, 612);
            return ShellOf(new SampleHost
            {
                Status = new SyncStatus(SyncState.Working, [], LastSuccess: SampleHost.Now) { Answered = answer },
                Settled = new SyncStatus(SyncState.NeedsAgreement, [], 612, SampleHost.Now) { Pending = new PendingDeletions(612, 612, ["Archives/2024", "Archives/2025"], CanLeaveOut: true) },
                Answered = answer,
                Deletions = new DeletionProgress(245, 612),
                Progress = new SyncProgress(0, 0, 0, 0, string.Empty, IsUpload: false, 0, 0, 0, Remaining: null) { DeletedDone = 245, DeletedTotal = 612 },
            });
        }
    }

    /// <summary>The question about files that were just left out and that Tidhold still holds.</summary>
    public static ShellViewModel LeftoverShell
    {
        get
        {
            var host = new SampleHost { Added = SampleHost.SeveralFolders, StillThere = new LeftOutEntries([], 1240, 3) };
            var shell = ShellOf(host);
            shell.Select(1);
            var folders = (FoldersViewModel)shell.Pages[1].Page;
            folders.ChangeCommand.Execute(folders.Rows[1]);
            folders.Editor?.SaveCommand.Execute(null);
            return shell;
        }
    }

    /// <summary>While a folder is added, whose files are only on the computer so far.</summary>
    public static ShellViewModel NewFolderShell
    {
        get
        {
            var host = new SampleHost
            {
                OnComputer =
                [
                    new KnownEntry("Impôts", IsFolder: true), new KnownEntry("Mots de passe", IsFolder: true), new KnownEntry("Recettes", IsFolder: true),
                    new KnownEntry("Mots de passe/Famille.kdbx", IsFolder: false), new KnownEntry("Mots de passe/Lisez-moi.txt", IsFolder: false), new KnownEntry("Lettre.docx", IsFolder: false),
                ],
            };
            var shell = ShellOf(host);
            shell.Select(1);
            var folders = (FoldersViewModel)shell.Pages[1].Page;
            folders.AddFolderCommand.Execute(null);
            return shell;
        }
    }

    /// <summary>While a folder someone shares to read only is added.</summary>
    public static ShellViewModel NewShareShell
    {
        get
        {
            var shell = ShellOf(new SampleHost { OnComputer = [new KnownEntry("Desserts", IsFolder: true)] });
            shell.Select(1);
            var folders = (FoldersViewModel)shell.Pages[1].Page;
            folders.AddFolderCommand.Execute(null);
            if (folders.Editor is { } editor)
            {
                editor.ChosenSource = editor.Sources[1];
            }

            return shell;
        }
    }

    /// <summary>Two other computers with the same folder: one with other exclusions, one with the same.</summary>
    public static ShellViewModel ComparedShell
    {
        get
        {
            var own = new Guid(3, 0, 0, new byte[8]);
            var host = new SampleHost();
            var profile = host.Profile is { } known ? known with { ChoicesId = own, ExcludedFolders = ["Archives", "Brouillons"] } : null;
            IReadOnlyList<ComputerChoices> choices =
            [
                SampleHost.OtherChoices,
                new(new Guid(2, 0, 0, new byte[8]), "PORTABLE", IsCommon: false, SampleHost.Now, ["Archives", "Brouillons"], []) { SeenAt = SampleHost.Now },
                new(own, "PC", IsCommon: false, SampleHost.Now, ["Archives", "Brouillons"], []) { SeenAt = SampleHost.Now },
            ];
            var shell = ShellOf(new SampleHost { Profile = profile, Choices = choices });
            shell.Select(1);
            return shell;
        }
    }

    /// <summary>While the folder of a second computer is linked: the first one has exclusions already.</summary>
    public static ShellViewModel OtherChoicesShell
    {
        get
        {
            var shell = ShellOf(new SampleHost { Profile = null, Choices = [SampleHost.OtherChoices] });
            if (shell.Page is SignInViewModel page)
            {
                (page.Server, page.UserName, page.Password, page.Folder) = ("cloud.example.org", "camille", "sample", SampleHost.Home("Tidhold"));
                page.ConnectCommand.Execute(null);
            }

            return shell;
        }
    }

    /// <summary>While the folders of a computer that was installed anew are found again.</summary>
    public static ShellViewModel RestoreShell
    {
        get
        {
            var shell = ShellOf(new SampleHost { Profile = null });
            if (shell.Page is SignInViewModel page)
            {
                (page.Server, page.UserName, page.Password) = ("cloud.example.org", "camille", "sample");
                page.Restore.SearchCommand.Execute(null);
            }

            return shell;
        }
    }

    /// <summary>While another computer leaves out more.</summary>
    public static ShellViewModel OfferShell
    {
        get
        {
            var shell = ShellOf(new SampleHost { Added = SampleHost.SeveralFolders, Choices = [SampleHost.OtherChoices] });
            shell.Select(1);
            return shell;
        }
    }

    /// <summary>After two computers were linked with folders that differ.</summary>
    public static ShellViewModel ConflictsShell
    {
        get
        {
            var shell = ShellOf(new SampleHost
            {
                Status = new SyncStatus(SyncState.HasProblems, [], LastSuccess: SampleHost.Now)
                {
                    Conflicts =
                    [
                        "Budget familial (conflict PC 2026-12-26 11-05-12).ods", "Papiers/Assurance (conflict PC 2026-12-26 11-05-14).pdf",
                        "Papiers/Lettre (conflict PC 2026-12-26 11-05-14).docx", "Recettes/Galette (conflict PC 2026-12-26 11-05-15).txt",
                    ],
                },
            });
            shell.Select(2);
            return shell;
        }
    }

    /// <summary>Before there is a link.</summary>
    public static ShellViewModel UnlinkedShell => ShellOf(new SampleHost { Profile = null });

    private static ShellViewModel ShellOf(SampleHost host) => new(host, host, host, Clock);

    // The samples are of one day, whatever the day they are shown.
    private sealed class SampleClock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => SampleHost.Now;
    }
}
