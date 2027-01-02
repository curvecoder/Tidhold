# Synchronise your folders with Tidhold Sync

[Documentation](../README.md) · [Version française](tidhold-sync.fr.md)

Tidhold Sync keeps folders of your computer the same as your Tidhold files. You work in them as in any others, even
without a connection. Your changes are sent by themselves, and those of your other devices arrive the same way. The
application runs on Windows and on Linux.

> Tidhold Sync is still on trial. Start with a folder of copies, not with the only copy of your files. Synchronising does
> not replace a backup: a file deleted on one side is deleted on the other.

![The main screen of Tidhold Sync](../images/sync/main.en.png)

## Install the application

The files are on the page of the [latest release](https://github.com/curvecoder/Tidhold/releases/latest). You do not need
to be an administrator of the computer.

### On Windows

1. Download `TidholdSync-win-x64-Setup.exe` and open it.
2. Windows may show a warning, because the installer has no paid certificate. To go on, select **More info**, then **Run
   anyway**.

The application is installed for you alone, in `%LOCALAPPDATA%\TidholdSync`, and appears in the Start menu.

### On Linux

1. Download `TidholdSync-linux-x64.AppImage` and put it in a folder of yours, such as `~/Applications`. It must be able
   to stay there: updates replace that file.
2. Make it executable, then start it:

   ```sh
   chmod +x ~/Applications/TidholdSync-linux-x64.AppImage
   ~/Applications/TidholdSync-linux-x64.AppImage
   ```

If you see `Cannot mount AppImage`, FUSE is missing. On Ubuntu 24.04 and Debian 13, install the package `libfuse2t64`. On
older versions its name is `libfuse2`.

Some desktops, GNOME among them, show no icon near the clock. Start the application again to get its window back.

### Check the downloaded file

This step is optional. The file `SHA256SUMS.txt` on the same page gives the digest of each file. Compare it with the one
you get from `Get-FileHash` on Windows or `sha256sum` on Linux. The
[installation page of the server](../operations/installation.md) explains how to check the signature of that list.

## Link the computer to your account

![The sign-in screen](../images/sync/sign-in.en.png)

1. In Tidhold, open **My account**, then the **App passwords** part. Make a password for this computer. You can limit it
   to a folder: only that folder is then synchronised. If you do not see this part, ask the administrator to turn WebDAV
   on.
2. In Tidhold Sync, give the address of Tidhold, your user name and that password.
3. Choose the folder of the computer.
4. Leave **Folder in Tidhold** empty to follow all your files, or name the only folder to follow.
5. Select **Link**.

If another of your computers already leaves something out, its exclusions are shown. Leave them ticked to use them here
too, then select **Link** again. See [Use the same exclusions on several computers](#use-the-same-exclusions-on-several-computers).

### When the folder already holds files

Tidhold Sync compares both sides and receives what the computer lacks. For the rest, choose under **Files already in the
folder**:

- **Keep both versions of a file that differs:** the files that are only on the computer are sent to Tidhold. A file that
  differs between the two sides is kept twice. This is the choice for two folders that complete each other.
- **Tidhold is right:** the version of Tidhold replaces the one of the computer, which goes to the trash of the computer.
  Files that are only on the computer do not move. Once the comparison is done, the **To check** page tells how many they
  are, and you send them, keep them without synchronising, or put them in the trash. This is the choice for an old copy of
  your files, or for a computer that you link again.

A file that is the same on both
sides is only compared: the server gives a digest of its content, and nothing is downloaded. Two disks that were already
copies of each other are therefore linked without moving their content again.

You can choose a whole disk, such as `D:\`. The trash of the system and the folders Windows or Linux keeps on it are left
out. The disk that holds Windows and your personal folder is refused.

## Synchronise other folders

![The synchronised folders](../images/sync/folders.en.png)

The folder chosen at the start is the main one. Unless you chose a folder of Tidhold, it follows all your files, and each
new folder made in Tidhold arrives there. To have it follow only one, select **Change** and choose that folder. You can add
other folders, which stay where they are on the computer. For instance, `D:\Photos` can follow the `Photos` folder of Tidhold.

1. Open **Folders**, select **Add a folder** and choose a folder of the computer.
2. Choose the folder of Tidhold that goes with it, or type a new name to create one.
3. Clear the folders and files to leave out, then select **Save**. The list shows what is on the computer and in Tidhold.
   What you clear is never sent.

![Adding a folder, with a password database left out](../images/sync/new-folder.en.png)

The files may exist on one side only. To bring a folder that is only in Tidhold to the computer, choose an empty folder in
the first step.

An added folder is no longer updated in the main one, so that you do not hold the same files twice. The copy that was
already there stays: you can delete it, and nothing changes in Tidhold.

**A folder may hold another one that is already synchronised.** Each keeps its own files: the outer one leaves out what the
other synchronises, and its box is greyed out. Two links cannot have the very same folder.

**For a single file**, such as a password database, select **Add a file**. When it is only in Tidhold, go through **Add a
folder** and select the file in the list. The rest of its folder is neither read nor sent.

The menu of each line changes a link at any time:

- **Change:** another place, another folder of Tidhold, or other files left out. To change the place, move the files
  first, then give the new folder: nothing is sent or downloaded again.
- **Pause:** the other folders go on. The pause ends the next time the application starts.
- **Remove:** the folder is no longer synchronised, and its files stay on both sides. The other folders go on leaving
  it out. To have it there again, change one of them and select it. You can remove the main folder too, as long as another one
  is left. A folder added later may follow all your files again, if you leave **Folder in Tidhold** empty.

## Synchronise what others share with you

A folder or a file that someone shares with you can be on your computer too.

1. Open **Folders**, select **Add a folder** and choose an empty folder of the computer.
2. Under **Where in Tidhold**, choose the share. The name of its owner is in brackets. You only see this choice when
   someone shares something with you.
3. Leave **Folder in Tidhold** empty to follow the whole share, or choose one of its folders. Then select **Save**.

![Choosing a shared folder that is read-only](../images/sync/new-share.en.png)

What happens next depends on what the owner allows:

- **You may change it:** changes go both ways. The files you add count in the owner's space.
- **You may only read it:** you receive changes and never send any. A file you delete comes back. A file you change or add
  stays on your computer, and the **To check** page tells you so. If the owner later lets you change the folder, those
  files are sent: delete the ones you would rather keep to yourself first.

When the owner renames or moves the folder, synchronisation goes on. When the owner stops sharing it, synchronisation
stops too, and your copy stays on the computer. If a file shared on its own gets another name, remove the link and add it
again.

With an app password limited to a folder, shares are not offered. After a cut, a large file sent to a share starts again
from the beginning.

## Free space on the computer

Tidhold Sync keeps the real files, whole and usable without a connection. A synchronised folder therefore takes the same
space as in Tidhold. To keep files in Tidhold without having them on the computer, clear them first, then delete them from
the computer. Deleted without being cleared, they would be deleted in Tidhold too.

The choice is kept when you rename a folder above. If you rename the cleared entry itself, it is taken for a new one: clear
it again.

## Leave out files or folders by their name

To leave out the same thing everywhere, open **Folders > Change** and use the **Exclusion filters**. Choose **Files** or
**Folders**, write a name or a pattern, then select **Add**:

| Filter | Leaves out |
|---|---|
| Files, `*.tmp` | Every file ending in `.tmp`. A folder of that name is still synchronised |
| Folders, `node_modules` | Every folder of that name with its content, at any depth |
| Folders, `/build` | Only the folder `build` at the first level |

`*` stands for several characters and `?` for one. Capitals make no difference. A filter that begins with a folder, such
as `work/*.key`, follows that folder when you rename it. A new folder starts with the filters of the main one that are
simple names, and you may remove them. If you remove a filter, both sides are compared again and nothing is deleted.

When you save, the application tells how many of the files you have just left out are still in Tidhold:

- **Keep in Tidhold:** they stay on both sides, and no longer follow each other's changes.
- **Move to the trash of Tidhold:** only the copies in Tidhold go. What was added or changed there meanwhile stays. The files on this computer stay. Another computer that
  synchronises them deletes its copy too, unless it leaves them out as well.

Thousands of files may take an hour to go. Meanwhile you can pause, or exclude something else. Other changes to the folders
wait for their turn, and a message says so. **Stop** interrupts the move to the trash, and you can go on with it later.

The question also comes for what you clear in the list. It never comes for files that others share with you, nor for what
you had already left out.

### Use the same exclusions on several computers

Each computer tells Tidhold what it leaves out of a folder. Only your account can read it, even in a folder that is shared.
Nothing is taken from another computer without your agreement:

- When you link or add a folder, the exclusions of your other computers are shown. Select **Use here too**: they join the
  lists of the page, where you can remove some before you save.
- When another computer leaves out something more later, the **Folders** page says so. **View** opens the folder to look at
  it, and **Ignore** puts the message away until the next change.

To know whether your computers have the same exclusions, open **Folders > Change**:

![Exclusions of a folder compared with those of two other computers](../images/sync/compared.en.png)

- **Same exclusions as…**: both lists are identical.
- **Exclusions differ from…**: the page shows what is only left out there, then what is only left out here. Select **Show
  all** when the list is long.
- The date tells when each computer last confirmed its list. A computer that has been off for a long time may have an old
  one.

The comparison takes your changes into account before you save them.

To stop choosing each time, tick **Keep the same exclusions on my computers** in **Folders > Change**, on each computer
concerned. Each computer adds its list to that of the others, and they all have the same one from then on. After that, the last change made on one of
them is made on the others within a quarter of an hour. A computer where the box is not ticked keeps its own list. A laptop
with a small disk can therefore leave out more than the others.

Leaving out more never deletes a file. If you remove an exclusion, the files come back on the computers that follow it.
The command without a window does not take part in this.

## Between Linux and Windows

Linux accepts names that Windows cannot store. Nothing is lost or overwritten: those files stay where they are, and the
**To check** page lists them.

- **Characters Windows refuses:** `< > : " | ? *`, a dot or a space at the end, or a reserved name such as `CON`. By default
  Tidhold refuses these names too, even when the server runs on Linux. The file therefore stays on the Linux computer.
  Rename it to have it sent.
- **Names that differ only by capital letters**, such as `Photo.jpg` and `photo.jpg`: Tidhold and Linux computers keep
  both. A Windows computer receives only one. Rename one of them on Linux or in Tidhold to have both everywhere. Folders
  follow the same rule: one arrives with its content, the other stays whole in Tidhold.

## Follow the synchronisation

![A synchronisation under way](../images/sync/moving.en.png)

The main screen shows how many files and how much data have moved, the current file, the speed and the time left. At first
it says **Comparing files…** without a percentage: the total is known only once both sides are compared.

Several folders are synchronised at the same time, each one file after the other. The numbers at the top count them all.
Below, each folder that sends or receives files has its own line, with its current file. The **Folders** page also shows
what each folder is doing.

![Two folders that send files at the same time](../images/sync/moving-folders.en.png)

Adding, changing or removing a folder does not stop those it has nothing in common with. If it takes files from another
folder or gives some back, that other folder stops for a moment, then compares its files again. Files already sent are not
sent again. This is always the case for a main folder that follows all your files.

Copies come first. The deletions follow, and the page counts them apart: "3,508 of 14,032 deletions". Thousands of them
take several minutes.

Below, **Recent changes** lists the last files sent, received or deleted. **Hide** removes the list and stops updating it,
which keeps the page short during a large synchronisation. **Show** brings it back up to date.

A folder renamed or moved in Tidhold is renamed or moved on the computer too, without downloading it again. A file you had
just added to its old place stays there, and is sent from there.

A new or modified file is sent or received a few seconds after the end of its writing, whatever the size of the folder. A
file that changes often, such as a journal, is sent less often, about once a minute, and only while nothing writes in it.

A move or a deletion takes a little longer, up to about a minute. Tidhold Sync first compares both sides, to tell one from
the other and to count what would be deleted. New files wait with it, since one of them may be the file that moved. After
each comparison it rests for a while, longer for a large folder. **Synchronise now** does not wait. Once an hour, the whole
folder is read to be safe.

A change is seen by the size and the date of a file. The rare programs that write in a file without changing either, such as
VeraCrypt with its default settings, go unnoticed: make them change the date.

Closing the window stops nothing. Tidhold Sync goes on behind its icon near the clock. To stop it for good, choose
**Quit** in the menu of that icon or in the settings.

## When a file needs your opinion

![The files to check](../images/sync/review.en.png)

The **To check** screen gathers three situations:

- **Changed on both sides.** The same file changed on two devices before they synchronised. Both versions are there, and
  the name of the second one holds `conflict`, the computer and the date. Open them, then choose the one to keep, or
  **Keep both**. The version you set aside goes to the trash.
- **Deletions that wait.** Many files went away at once, or a file you synchronise alone. Tidhold Sync stops and asks what
  to do, as explained below.
- **Not synchronised.** These files are sorted by folder. Open a folder to see the reason under the name of each file. Most
  often it is open in another program, or the disk is full. Four cases need a word:
  - **A link to another place.** Tidhold Sync does not follow symbolic links. The file a link leads to is synchronised if
    it is in the folder as well.
  - **A name with characters that are not allowed.** Some do not show, as when a star or an accent was converted badly.
    Rename the file, and it goes with the next synchronisation.
  - **A file that is too large.** Tidhold refuses files over 10 GiB by default. An administrator can raise
    `Tidhold:Files:MaximumUploadBytes` in the settings.
  - **A folder whose name a file of the server has.** The folder also holds something you left out, so Tidhold Sync does not
    rename it by itself: what you left out could then be sent. Rename the folder or the file.

### Settle many conflicts at once

![Many files changed on both sides](../images/sync/conflicts.en.png)

As soon as there are several conflicts, **Settle all the conflicts at once** appears above the list. If you synchronise several
folders, choose one or all of them. Then choose what to keep: the originals, the copies, or both versions. The application tells how many files are concerned
and asks you to confirm. The versions you set aside go to the trash of the computer.

A file that is open in another program, or that has just changed, stays in the list. Nothing is done to it.

### Exclude or ignore files that are not synchronised

![Files that are not synchronised, by folder](../images/sync/problems.en.png)

Tick a whole folder or only some files, then choose:

- **Exclude** leaves them out for good. The application first shows the list and asks you to confirm, because a folder is
  excluded with all it holds, including the files that went well. If Tidhold has a copy, it offers to put it in the trash.
  They appear cleared in **Folders > Change**. To undo it, remove the filter there.
- **Ignore** only takes them off the list. The application tries again at each synchronisation, and an ignored file goes as
  soon as nothing stops it. If something else stops it, it comes back to the list. **Show them again** brings back every
  ignored file.

The button at the end of each line opens the folder on the computer. A file synchronised alone can be ignored but not
excluded. Remove it in **Folders** instead. When two names differ only by their capital letters, the application refuses to
exclude one of them, because the other would be excluded too.

### Answer for deletions that wait

![Deletions that wait](../images/sync/deletions.en.png)

Tidhold Sync tells which side the files are gone from, how many there are and in which folders. When both sides lost some,
each has its own line. Nothing changes until you choose, not even
the other files of that folder. Your other synchronised folders go on.

- **Put back:** the files are sent to Tidhold again, or downloaded to the computer. This is the right choice after a
  mistake.
- **Keep without synchronising:** the files stay where they still are, and their folder is cleared. They no longer have a
  copy on the other side. You can select that folder again later with **Folders > Change**.
- **Delete too:** the files are deleted on the other side. They go to the trash.

One click is enough. Tidhold Sync ends the comparison under way, then applies your answer and shows how far it is. If other
files go away meanwhile, it shows the new list and asks again.

The second choice is not offered for a file synchronised alone, nor when too many different folders are concerned.

### Answer for protected files

In a [protected folder](protected-folders.md), what is changed on the computer is undone without a question. When there is a lot
of it at once, Tidhold Sync asks you first, because a program may be doing it.

## Get a deleted or replaced file back

- **Deleted or replaced on this computer by the synchronisation:** it stays 30 days in `.tidhold-sync/trash`, a hidden
  folder inside each synchronised one.
- **Deleted on the server:** open the **Trash** of Tidhold and select **Restore**.
- **Replaced on the server:** open the **Versions** of the file in Tidhold.

## Change the settings

![The settings](../images/sync/settings.en.png)

- **Start Tidhold Sync when you sign in to this computer:** the application then starts without showing its window.
- **Draw the window with the graphics card:** to try if the window is slow. The application then takes about twice as much
  memory. The choice applies the next time Tidhold Sync starts.
- **Ask before deleting more than:** the number of files and the share of a folder from which Tidhold Sync waits for your
  answer. Higher limits also apply to the deletions that already wait, which may then go without another question.
- **Working folder:** Tidhold Sync notes the files it knows there. **Move** puts it on another disk.
- **Version:** the application looks for an update once a day. When there is one, the **Install version** button appears in
  the side bar. Tidhold Sync closes properly, installs it and starts again. An update that the Tidhold release key did not
  sign is refused.
- **Stop synchronising:** the computer forgets your account. Your files stay on both sides.

Updates are looked for on GitHub, which therefore sees the IP address of your computer. To avoid it, set `CheckUpdates`
to `false`. This setting and all the others are described in
[Settings of Tidhold Sync](../sync-configuration.md).

## Synchronise a computer without a screen

The archive `tidhold-sync-<version>-linux-x64.tar.gz` holds the same engine without a window. There is a `linux-arm64`
archive too. Install it in a folder of yours, then link the computer:

```sh
mkdir -p ~/.local/lib/tidhold-sync
tar -xzf tidhold-sync-<version>-linux-x64.tar.gz -C ~/.local/lib/tidhold-sync
~/.local/lib/tidhold-sync/tidhold-sync connect https://<your domain> <user name> ~/Tidhold
```

The app password is asked for next, and is not shown.

To synchronise other folders, a single file, or to leave something out:

```sh
tidhold-sync add ~/Photos Photos --without Drafts
tidhold-sync add ~/Documents Papers --file "Passwords.kdbx"
tidhold-sync leave-out ~/Photos Drafts/2025
tidhold-sync leave-out ~/Photos --files-like "*.tmp" --folders-like Exports --trash-in-tidhold
tidhold-sync change ~/Photos /mnt/disk/Photos
tidhold-sync remove ~/Photos
tidhold-sync list
```

To follow what someone shares with you, list the shares first, then use the name shown. `/` stands for the whole share:

```sh
tidhold-sync shares
tidhold-sync add ~/Recipes / --share "Recipes (Paul)"
```

Stop the synchronisation before these commands, then start it again. When many files are gone from one side, the program
stops and shows the three possible commands: delete too, put back, or keep without synchronising.

To keep the synchronisation running, create `~/.config/systemd/user/tidhold-sync.service`:

```ini
[Unit]
Description=Tidhold Sync

[Service]
ExecStart=%h/.local/lib/tidhold-sync/tidhold-sync run
Restart=on-failure
RestartSec=30

[Install]
WantedBy=default.target
```

Then run:

```sh
systemctl --user enable --now tidhold-sync
loginctl enable-linger
```

The last command keeps the service running while you are not signed in. This version does not update itself: stop the
service, replace the files with those of the new archive, then start it again.

When the app password was revoked, make another one in Tidhold, then give it with `tidhold-sync password`.

Do not use the application and `tidhold-sync` at the same time for the same account: the second one to start stops and
says so.

## Find a reinstalled computer again

The application backs up your linked folders, your exclusions and the settings of the window in your Tidhold account, after
each change. It never sends the password. The date of the last backup is in the **Settings**, under **Back up this computer
in Tidhold**. Clear that box to stop: the existing backup is then deleted.

To take everything back after a new installation:

1. Install Tidhold Sync, then give the server, your user name and an app password.
2. Select **Find a backed up computer** and choose the computer.
3. Check where each folder goes. Clear those you do not want: they are not copied here, even with a folder that holds
   them.
4. Select **Link these folders**.

![Folders of a backed up computer, ready to be linked](../images/sync/restore.en.png)

Files that are already there are compared with those of Tidhold. Nothing is deleted, and when two versions differ, you keep
both. If a folder cannot be linked, the others still are, and the application tells you why.

You can also take the folders of another computer, even with another system: choose a new place for each of them then. The
former computer does not change.

- Tidhold keeps the backup of a computer for one year after its last word, unless your administrator changed that time.
- An app password limited to one folder does not allow this backup.
- The `tidhold-sync` command makes no backup.

The folder of the settings itself, `%APPDATA%\tidhold-sync` on Windows and `~/.config/tidhold-sync` on Linux, cannot be
synchronised: an old version could replace the settings in use.

## Uninstall

1. In the settings, select **Stop synchronising**, then **Forget**.
2. On Windows, uninstall **Tidhold Sync** from the **Installed apps**. On Linux, clear the start with the session, quit
   the application and delete the AppImage file.
3. In Tidhold, revoke the app password of this computer.

The synchronised folder stays in place, with all its files. You can delete what Tidhold Sync kept for itself:
`%LOCALAPPDATA%\tidhold-sync` and `%APPDATA%\tidhold-sync` on Windows, `~/.local/share/tidhold-sync` and
`~/.config/tidhold-sync` on Linux.

## When something goes wrong

| What you see | What to do |
|---|---|
| **The server does not answer** | Nothing if the cut is short: Tidhold Sync tries again by itself. Otherwise, check that Tidhold opens in the browser. |
| **The server limits the requests** | Nothing. The server makes very large synchronisations wait now and then, and the files go on at the time shown. If it happens often, an administrator can raise `Tidhold:RateLimiting:SyncPermitLimit` in the settings of Tidhold. |
| **App password refused** | Make a new one in Tidhold, for the same folder, and give it in the settings. |
| **Folder not found** | Plug the disk back in, or put the folder back in its place. Nothing is deleted meanwhile. |
| **Folder of another computer** | Another synchronisation program probably copied the whole folder, with the mark Tidhold Sync leaves in it. If the folder is yours, select **Take this folder back** in **Folders**: the files are compared again and nothing is deleted. Then exclude `.tidhold-sync` in the other program. |
| **Folder missing from Tidhold** | It was renamed or deleted there. Put it back, or choose another one with **Folders > Change**. Your files stay on the computer. If it was renamed, the main folder downloads it too, under its new name. |
| The window is slow or jerky | Select **Draw the window with the graphics card** in the settings, then quit Tidhold Sync and start it again. |
| A file deleted directly on the disk of the server comes back | This is intended: Tidhold Sync takes it for a lost file. Delete it in Tidhold. |

The application writes its errors to `journal.log`, in `%LOCALAPPDATA%\tidhold-sync` on Windows and in
`~/.local/share/tidhold-sync` on Linux.
