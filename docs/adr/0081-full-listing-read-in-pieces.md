# ADR-0081: The full listing of the server never held in memory

**Date**: 2027-01-01
**Status**: accepted
**Deciders**: the maintainer

## Context

ADR-0074 left one list in memory: all that the server holds, read when a folder is linked and once a day. On 140,000 files it
took about 70 MB. .NET keeps that memory afterwards, since an application at rest asks for none and nothing is collected.
The first listing of the day comes a minute after the start of the computer, so the user always saw the high figure and never
the one ADR-0074 announced.

## Decision

- The entries of the listing are given one after the other by the client of the server, and written at once in a temporary
  table of the database, 500 at a time.
- What is gone or older on the server is found by comparing that table with what is known, in the database. The rules do not
  change. The random states of the tests compare both ways.
- Nothing known is touched before the listing is complete. Then only what differs is written, in one transaction with the
  place in the journal.
- The comparison of both sides is apart from the work it leads to. Its lists can go as soon as the plan is made, while a first
  synchronisation goes on for hours.
- A test fails when the paths of a listing are still held once it is read.

## Alternatives Considered

### Ask for the listing folder by folder
- **Pros**: no temporary table.
- **Cons**: tens of thousands of requests, and a listing that stands for no single place in the journal.
- **Why not**: the comparison with the journal needs one moment for all.

### Compare the listing with what is known while it is read
- **Pros**: nothing written for the entries that are the same.
- **Cons**: what is missing is only known at the end, and a listing that is cut must leave nothing behind.
- **Why not**: both need the list of what was seen, which is this table.

### Settings of the .NET collector
- **Pros**: one line.
- **Cons**: 165 MB at rest on the same folder, with and without the setting that saves memory.
- **Why not**: nothing is gained where it lasts.

## Consequences

### Positive
- On Linux, with 140,000 files in 40,000 folders and no window, the application takes 168 MB after a full listing instead of
  238. That is what it takes when it has read no listing.

### Negative
- The listing is written on the disk once a day, in the temporary folder of the system, about 12 MB for 140,000 files. SQLite
  deletes that file as soon as it is opened or closed, and only the user can read it.
- A first synchronisation still holds the plan of all the files while it runs: 285 MB on the same folder, for 307 before. The
  next start takes 165 MB.

### Risks
- A listing that cannot be written, as on a full disk, ends the round. Nothing was changed, and the next one tries again.
