# Protect a folder

[Documentation](../README.md) · [Version française](protected-folders.fr.md)

Some files should never change again: photos, scanned papers, archives. Once their folder is protected, Tidhold refuses to
change, rename or delete them. A mistake, or malicious software on one of your computers, can then no longer damage them. You
can still add files to the folder.

The protection holds whatever the way in: the site, WebDAV, Tidhold Sync, the applications of a phone, and the people you
share the folder with.

## Protect the folder

1. On the site, open **My files** and find the folder.
2. On its row, select **Protect**, then confirm.

A shield appears next to its name. Everything in it is protected, subfolders included.

Only your own folders can be protected, not those others share with you. A folder that contains a protected one can no longer
be moved or deleted either.

## Change or delete something

1. Open the protected folder and select **Unlock**.
2. Type your password, then the code of your authenticator app or your passkey if you use one.
3. Make your changes, on the site or from a computer.
4. Select **Lock now**. If you forget, the folder locks itself after 30 minutes, or after the time your administrator chose.

While the folder is unlocked, nothing protects it. To remove the protection for good, unlock it, then select **Stop
protecting**.

## What Tidhold Sync does

When a protected file changes on the computer, Tidhold Sync undoes the change:

- **A changed file:** the version of Tidhold takes its place back. The one of the computer goes to the trash of Tidhold Sync,
  where you can [get it back](tidhold-sync.md#get-a-deleted-or-replaced-file-back).
- **A deleted file:** it is downloaded again.
- **A renamed or moved file or folder:** it gets its name and its place back.

When many files changed at once, a program may be damaging them. Tidhold Sync then stops synchronising that folder and asks
you in **To check**. Find out first which program changes them, then select **Put Tidhold's versions back**. The limits are
the same as for [deletions that wait](tidhold-sync.md#answer-for-deletions-that-wait).

![Many protected files changed on the computer](../images/sync/protected.en.png)

If you have changes to keep, unlock the folder before you make them. Changes made while it was locked are undone, even when
you unlock it afterwards.

## Be told of attempts

When a device, a program or another person tries to change a protected folder, Tidhold refuses and tells you in **Activity**.
Tidhold Sync makes no such request. What it put back is in its recent changes.

## Limits

- **This is not a backup.** If the disk of the server fails, protected files are lost like the others. Keep a
  [backup](../operations/backups.md).
- **An administrator keeps their powers.** The one of the machine can change the files on the disk. The one of Tidhold can
  reset your password or delete your account.
- **Old versions of the files** still expire after the usual time. The file itself stays.
- **Save finished files.** A program that writes a file in several goes, while editing a video for instance, may have its first
  version sent and then put back in place of the next one. Work in another folder, then move the result into the protected one.
- **Malicious software can still add files** to the folder. Unlock it to delete them.
