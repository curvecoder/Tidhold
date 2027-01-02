# ADR-0059: Tidhold Sync, a folder synchronisation client for Windows and Linux

**Date**: 2026-12-26
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

A computer reaches Tidhold through a network drive (ADR 0027). Nothing is kept on the computer, Windows refuses files over
50 MB on such a drive, and nothing works offline. A Nextcloud user who moves to Tidhold loses the folder that was the same
on every computer. A synchronisation tool deletes files by design, so a mistake in it loses data on both sides at once.

The server already refuses to replace a version the client has not seen (`If-Match`, ADR 0044), keeps versions and has a
trash. Four things are missing: a list of what changed since a given moment, a signal that something changed, the original
date of a file, and the resumption of a large upload.

## Decision

Tidhold gets its own client, in this repository, in .NET 10 for Windows and Linux.

**Server.**

- **Change journal.** Every write, move and deletion adds the path it touched to a journal per account, with an increasing
  number. A client sends the last number it saw and receives the present state of each path touched since. A number older
  than the journal keeps, or unknown after a restored backup, answers "start again from a full listing". The client also
  asks for a full listing at regular intervals, which finds what was changed on the disk outside Tidhold.
- **Entity tags stay as they are** (ADR 0044): the date the server wrote the file, and its length. A client never sets
  that date, because two contents of the same length could then carry the same tag. The original date it sends is kept
  beside, in the database, for the version it came with, and given back to the other computers.
- **A proven absence.** The server says an entry is `missing` only when the disk says so. What it cannot read or open is
  `unavailable`. On Linux the folder of an unmounted disk still exists, empty, so each storage location now holds a marker
  file. Without it the location is unavailable to every part of Tidhold, not only to synchronisation.
- **A full listing** is described and sent a few entries at a time (`Tidhold:Sync:EntriesReadAtOnce`). The original dates of a
  whole home, read at once until 2026-12-30, took 22 to 34 MB for 100,000 files on the test computer. The listing now keeps about 1 MB.
- **Moves** keep the tag, the versions, the shares and the links of an entry.
- **Signal.** An event stream tells the client that its account changed, without saying what. The client then reads the
  journal, and also reads it at regular intervals in case the stream is cut.
- **Large uploads** are sent in parts to `.uploads`, each checked by its SHA-256 and flushed to the disk before it counts,
  resumed after an interruption, counted in the quota as they arrive, and published in one step under the
  same `If-Match` check, quota and replacement gate as any other upload.
- **Sign-in** uses an app password for files, limited to a folder when the user wants it, and revoked from the account page.
- **Space.** Paths are told from the folder a password opens. The server gives that folder a text without meaning, kept with
  the link. A new password that opens another folder is refused, or its files would be taken for those already here.

**Engine.** A library without interface compares three states: the computer, the server, and what both agreed on last
time, kept in a local SQLite database. A planner without any input or output turns the three states into operations, so
that every case can be tested. Its rules:

- A file changed on both sides is kept twice, the second under a name that says "conflict", the computer and the date.
- A file changed on one side and deleted on the other is kept.
- A file absent from a full listing is asked for by name before the computer's copy goes. A cursor the server does not know,
  because it is too old or because a backup was restored, forbids every deletion for that round. A file deleted elsewhere
  while a computer was away for longer than the journal keeps therefore comes back, which is the lesser harm.
- A file or a folder renamed on the computer is sent as a move, when one place only lost it and one only received it with the
  same date and length. Sent as a deletion and an upload, it would lose its versions, shares and links. The other computers
  see a deletion and a new file, and transfer it again.
- What a client writes on the server is noted until the journal tells of it. If the journal does not, the server was put back
  to an older backup, even when it still knows the cursor: nothing is deleted, and what is missing is sent again.
- A file the full listing no longer shows, or shows in an older version, without a line in the journal, is treated the same way.
  A file deleted directly on the disk of the server therefore comes back from the computers. It must be deleted in Tidhold.
- After a stop that was a cut, the disk may have lost files the database remembers, or brought old versions back. What was
  agreed on is forgotten wherever the folder differs, before anything else, so both sides are compared again: nothing is
  deleted, and two versions are both kept. This stays due until a round has read the folder, even over a clean stop.
- What the client writes must come back in the journal, each path by its own name. A path that does not come back is compared
  with a full listing: if the server does not hold it as it was written, an older backup was restored, and nothing is deleted.
- Each round that changes something writes the same mark in the folder and in the database. Two marks that differ mean that
  one of them comes from a backup of the computer, which is treated like a cut.
- A renamed file is sent as a move only if its content is the same, by its SHA-256. The same length and date are not enough.
- A deletion goes to the trash of the other side, never to a permanent removal. On the computer, the trash is a hidden
  folder at the top of the synchronised one, `.tidhold-sync/trash`, on the same disk, so that a rename is enough. It also
  receives the files a download replaces, and keeps them 30 days by default, counted with the later date of the computer and the server. It is only
  emptied when both clocks agree.
- The synchronised folder carries an identity. Without it, or with another one, nothing is done: it is the empty place of an
  absent disk, or another folder. A folder below it where another disk is mounted is left alone,
  and what was agreed on there is forgotten.
- When a round would delete all the files, or more than a set number or share of them, or when the folder is empty or on a disk that is
  no longer there, the client stops and asks.
- A download is written beside its target, checked, then renamed. A file that changes while it is sent is sent again.
- Names the other system cannot hold (reserved characters, names that differ only by case) are reported and left alone.
  Symbolic links are not followed.

**Programs.** `tidhold-sync` runs without a window, for a server or a script. A desktop application in Avalonia shows an
icon near the clock with the state, a pause, the last errors, the folders to synchronise and the conflicts. The app
password is kept in the system's own store: DPAPI on Windows, the Secret Service on Linux.

**Desktop application.**

- Its icon is the folder of Tidhold with a round orange mark. The same icon as Tidhold installed from the browser made
  people open the wrong one.
- It has the look of the web interface: the same side bar, colours, icons and words. A test compares its colours with those
  of `web/src/app.css`, and its texts in both languages.
- Each screen is an `.axaml` view with sample data, so that the Visual Studio previewer shows it filled.
- It runs the same engine as `tidhold-sync`, through the same linking code, on the same profile.
- Closing the window hides it and the synchronisation goes on. A second start shows the window of the first one, which is
  the way back on a desktop without icons near the clock. "Quit" is in the settings too, for the same reason.
- Progress counts files and bytes. The total is only known once both sides are compared, so the comparison shows no
  percentage. The time left is shown once the speed is steady.
- A top-level folder can be left out. It stays as it is on both sides and what was agreed on there is forgotten, so taking
  it back compares both sides again without deleting anything.
- The working folder, with the local database and the uploads under way, can be moved to another disk. The trash and the
  downloads under way stay in the synchronised folder, because a rename on the same disk is what makes a replacement
  complete or absent.

**First version.** It synchronises the user's own files. Folders shared by others came with ADR 0067. Files shown without
being downloaded, and phones, come later if they are needed.

## Alternatives Considered

### rclone bisync
- **Pros**: exists, free, tested with Tidhold's WebDAV for one-way copies.
- **Cons**: a command line, no signal, and its two-way mode was still labelled beta in the documentation found (2024).
- **Why not**: not suited to a family, and Tidhold could not guarantee its rules on conflicts and deletions.

### Making the server answer like Nextcloud
- **Pros**: a mature client for Windows and Linux, with files on demand.
- **Cons**: depends on properties and interfaces specific to Nextcloud, which can change with any of its releases.
- **Why not**: the maintainer of the client would decide when Tidhold breaks.

### Setting the original date on the file itself
- **Pros**: every client and the interface show it.
- **Cons**: the entity tag would need a revision number per file, read from the database for each entry of a listing.
- **Why not**: it weakens or slows down the check that prevents a file from being overwritten.

### A network drive only
- **Pros**: nothing to develop.
- **Cons**: nothing offline, slow on large folders, 50 MB limit on Windows.
- **Why not**: it does not replace a synchronised folder.

## Consequences

### Positive
- The rules that protect the files are Tidhold's own, and are tested against the real server.
- The journal and the resumed uploads also serve the web interface and other tools.

### Negative
- A second program to maintain, on two systems, with its own updates.
- The interface and WebDAV show the date the server received a file, not its original date.
- Without a paid certificate, Windows warns before the first start of the application.

### Risks
- The guard counts deletions, not replacements: a server taken over by someone could replace every file in one round. The
  originals stay in the trash of the computer.
- A backup of the server whose files are older than its database: the journal tells of a file the disk no longer holds, which
  looks like a deletion. The file of the computer goes to its trash, where it stays 30 days by default.
- A backup of the computer put back over the folder while the client runs. It must be stopped first.
- A folder deleted on a computer takes along a file another one adds in the same second. It is in the trash of the server.
- Loss of files through a defect. The planner is tested with random sequences of changes, cuts and conflicts on two
  computers and one server, and each sequence must end with no content lost. The first releases are marked as trials.
- The journal misses a write path. A test calls every route that writes and requires a line in the journal.
