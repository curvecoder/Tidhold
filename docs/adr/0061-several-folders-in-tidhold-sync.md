# ADR 0061: Several folders of the computer in Tidhold Sync

**Date**: 2026-12-27
**Status**: accepted. Extends ADR 0059
**Deciders**: maintainer, Claude

## Context

Tidhold Sync keeps one folder of the computer the same as the user's files. Whoever wants to synchronise `Documents` and
`Pictures` must move them into that folder first. People do not want to move their files, and other programs expect them
where they are. The folder chosen at the start cannot be changed either, except by forgetting the link and making it again.

## Decision

A computer has one **main folder**, as before, and any number of **added folders**. Each added folder goes with one folder
of the user's space in Tidhold, at any depth, such as `D:\Pictures` with `Pictures`.

- **One link per folder.** An added folder is a link of its own, with its own database, identity, trash and rounds. The
  engine does not change: every rule of ADR 0059 that protects the files applies to each folder alone. A layer between the
  engine and the server tells the paths from the folder in Tidhold, so it works with a 0.12.0 server.
- **One password.** Added folders use the address, the user and the app password of the main link. Changing the password
  changes it for all of them.
- **No file twice.** The main folder leaves out the folders that have a place of their own. This is worked out each time the
  link opens, from the links that exist, so that it cannot disagree with them. A copy that was already in the main folder
  stays there and is no longer updated.
- **A folder that is gone from Tidhold stops its link.** Renamed or deleted on the server, it must not look like a folder
  whose files were all deleted. Nothing is deleted on the computer until the folder is back or the user removes the link.
- **A single file.** A link may follow only some files of a folder, such as a password database. It reads nothing else there,
  neither on the computer nor in Tidhold, and the main folder leaves out these files only.
- **Files and folders left out.** The user leaves out any file or folder below a linked one, at any depth. It stays as it is
  on both sides, as a folder of the top already does (ADR 0059).
- **Adding deletes nothing.** The folder is created in Tidhold when it is not there. When both sides hold files, they are
  joined as at the first link: a file that differs is kept twice.
- **Removing deletes nothing.** The files stay on both sides, and the main folder goes on leaving that folder out, or it
  would download it at once. The user takes it back in the settings.
- **Links change at any time.** Each one is added, changed, paused or removed alone, while the others go on. Pointing a link
  to another folder of Tidhold compares both sides again as a new link does, so it deletes nothing either. A change closes
  only the links it takes something from or gives something back to: the round of a large folder would otherwise start again
  from the comparison. A main link that follows everything always gives up the folder that is added.
- **Changing the place** of a folder means moving its files first, then telling Tidhold Sync the new place. The identity kept
  in the folder proves that it is the same one.
- **What is left out is forgotten at once.** The agreement on a path ends when the choice is saved, not at the next round.
  Deleted here meanwhile, then taken back, it would otherwise be deleted in Tidhold. The same holds in the main link for what
  an added one takes.
- **A choice follows a renamed folder.** When a folder above a left-out path has a new name, the path below the new name is
  left out too, and saved before the round goes on. The left-out entry itself, once renamed, is a new one.
- **A move is not trusted.** At a change of place, what the new place lacks comes back from the server. Only what is deleted
  after the change is a deletion.
- **A file followed alone is never deleted without asking.** The copy a conflict makes of it is followed too.

## Alternatives Considered

### One link whose parts lie in several places
- **Pros**: one round, one state to show.
- **Cons**: the trash, the identity and the replacement by a rename all rely on one folder on one disk.
- **Why not**: it would rewrite the part of the engine that keeps the files safe.

### Symbolic links in the main folder
- **Pros**: nothing to add to the interface.
- **Cons**: a disk that is not there looks like an empty folder, and a link may lead back into the main folder.
- **Why not**: links are left alone on purpose (ADR 0059).

### One app password per folder, limited to it
- **Pros**: already possible with `--name`.
- **Cons**: one password to create and paste for each folder.
- **Why not**: too much work for the user. It stays possible.

## Consequences

### Positive
- Folders stay where the user and the other programs expect them.
- A disk that is unplugged stops only the folders it holds.

### Negative
- Each folder keeps a stream open and reads the journal: ten folders make ten times the small requests.
- A file moved from one folder to another is sent again.

### Risks
- A linked folder renamed in Tidhold is a new folder for the main link, which downloads it. Nothing is lost, but it takes
  space.
- An account may keep 20 streams open at once. Beyond that a link still works, at its regular interval.

## Note (T70)

- A comparison agrees on a file only if it did not change while it was read.
- A rename that only changes the case waits when the server received another version of the file meanwhile. The page to check names it.
- The copy a conflict makes has a shorter name when the mark would pass the 255 bytes a disk accepts.
