# ADR-0059: Tidhold Sync, a folder synchronisation client for Windows and Linux

**Date**: 2026-12-26
**Status**: proposed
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
- **Moves** keep the tag of a file, so a client recognises a file that disappeared from one place and appeared in another
  with the same tag, and moves its own copy instead of downloading it again.
- **Signal.** An event stream tells the client that its account changed, without saying what. The client then reads the
  journal, and also reads it at regular intervals in case the stream is cut.
- **Large uploads** are sent in parts to `.uploads`, resumed after an interruption, and published in one step under the
  same `If-Match` check, quota and replacement gate as any other upload.
- **Sign-in** uses an app password for files, limited to a folder when the user wants it, and revoked from the account page.

**Engine.** A library without interface compares three states: the computer, the server, and what both agreed on last
time, kept in a local SQLite database. A planner without any input or output turns the three states into operations, so
that every case can be tested. Its rules:

- A file changed on both sides is kept twice, the second under a name that says "conflict", the computer and the date.
- A file changed on one side and deleted on the other is kept.
- A deletion goes to the trash of the other side, never to a permanent removal.
- When a round would delete more than a set number or share of the files, or when the folder is empty or on a disk that is
  no longer there, the client stops and asks.
- A download is written beside its target, checked, then renamed. A file that changes while it is sent is sent again.
- Names the other system cannot hold (reserved characters, names that differ only by case) are reported and left alone.
  Symbolic links are not followed.

**Programs.** `tidhold-sync` runs without a window, for a server or a script. A desktop application in Avalonia shows an
icon near the clock with the state, a pause, the last errors, the folders to synchronise and the conflicts. The app
password is kept in the system's own store: DPAPI on Windows, the Secret Service on Linux.

**First version.** It synchronises the user's own files. Folders shared by others, files shown without being downloaded,
and phones come later, if they are needed.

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
- Loss of files through a defect. The planner is tested with random sequences of changes, cuts and conflicts on two
  computers and one server, and each sequence must end with no content lost. The first releases are marked as trials.
- The journal misses a write path. A test calls every route that writes and requires a line in the journal.
