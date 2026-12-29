# ADR-0076: Protected folders

**Date**: 2026-12-29
**Status**: accepted
**Deciders**: the maintainer, whose idea it is, and Claude for the design

## Context

Some folders never change once they are filled: photos, scans, archives. A malicious program on one computer, or a wrong
gesture, can still rewrite or delete them, and Tidhold Sync then carries the damage to the server and to every other
computer. The trash and the versions help afterwards, for a limited time and a limited number of versions. The server is the
only place a program on a computer cannot reach, so the refusal has to come from there.

## Decision

- The owner marks a folder of their home as protected. It covers everything below it.
- **What is there stays as it is.** The server refuses to replace, rename, move or delete it, to restore or delete one of
  its versions, and to move or delete a folder that contains a protected one. **What is new is accepted**: a file or a
  folder whose name is free, from the site, WebDAV, Tidhold Sync, a share, a drop link or the trash.
- The refusal is asked again once the home is held, at the last moment before the disk changes. It answers 403 with the
  type `protected-folder`.
- Protecting a folder asks for nothing. **Unlocking it asks for the password, and for the second factor when the account has
  one**, on the site only: no app password and no API token reaches these routes. It lasts for
  `Tidhold:ProtectedFolders:UnlockDuration`, or until the owner locks it again. The protection is removed only while the
  folder is unlocked.
- Protected folders do not nest. Protecting a folder that contains some replaces them, and an unlocked one moved into another
  leaves its protection to that one.
- The refusal also holds for the other names a disk takes for the same folder: another case, a short name of Windows, a dot
  added at the end. Locking waits for a change that was accepted before.
- Versions still expire after the time the server keeps them. The content of the file itself is what is protected.
- An attempt is told to the owner in the activity feed and its digests, grouped as the uploads are, unless the owner made it on
  the site, where the refusal is on the screen. It is a mark on the kind `FilesAdded`, for the reason given in ADR 0066:
  after a rollback, a new kind would break the feed of the previous release.
- Tidhold Sync asks the server which folders are protected with every round. There, a file changed on the computer goes to
  the trash of Tidhold Sync and the version of the server takes its place. A file deleted comes back, and a file or a folder
  renamed gets its name back without a download. A file with only another date is left alone. The server receives no request
  for these changes, so they are not in the activity feed: the application lists them as put back.
- The rules that stop many deletions also stop many of these repairs: nothing is done before the user answers, because a
  program may still be at work. It is a question of its own, and an answer about deletions is never taken for it.
- A file changed on both sides is kept twice, as anywhere else. The user chooses between them once the folder is unlocked.

## Alternatives Considered

### The protection in Tidhold Sync alone, as a kind of synchronisation
- **Pros**: no change on the server.
- **Cons**: another computer, WebDAV or a stolen app password would still change the files.
- **Why not**: the danger is the computer itself.

### A file system attribute or snapshots of the storage
- **Pros**: also covers an administrator of the machine.
- **Cons**: depends on the disk and on rights an unprivileged container does not have.
- **Why not**: it can be added below Tidhold by whoever runs the machine, and it would not tell the owner.

### Refuse new files too
- **Why not**: photos arrive all the time. A folder that takes nothing would be unlocked every day, which removes the point.

### The changed file kept beside the good one, as for a conflict
- **Cons**: it is a new file, so it would be sent to the protected folder.
- **Why not**: a program that encrypts a thousand photos would add a thousand files to the server.

## Consequences

### Positive
- A program on a computer, or a stolen app password, cannot alter what a protected folder holds.
- The user learns of it.

### Negative
- One more query for each file that is replaced or deleted. A new file costs none.
- Renaming one file in a protected folder needs an unlock.

### Risks
- A file sent before it was finished is protected as it was then, and Tidhold Sync undoes the end of the work. The guide says
  to work elsewhere and to move the result.
- New files are accepted, so a program can still fill the space of the account. The quota limits it.
- While a folder is unlocked, it is protected from nothing. The time is short and the site shows it.
- An administrator of the machine can change the files on its disk. One of Tidhold can reset the password and the second
  factor of an account, or delete it. This does not replace a backup.
- Whoever holds an open session and the password of the account can change its second factors, and then unlock its folders.
  That rule is older than this record (see `SecondFactorChangeGuard`).
- What is changed while the folder is unlocked, and not sent before it locks again, is undone.
- A release older than this one ignores the protection: after a rollback, the folders can be changed.
