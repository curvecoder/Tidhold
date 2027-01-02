# ADR-0074: Memory that hardly grows with the number of files

**Date**: 2026-12-29
**Status**: accepted
**Deciders**: maintainer

## Context

On 160,000 files in 40,000 folders, Tidhold Sync used 319 MB at rest. The list of the folder took 66 MB of it. Another 135 MB were what the last comparison had left behind: an application that does nothing asks for no memory, so .NET collects nothing. A comparison held both sides and what was agreed on whole, although nearly all of it was the same. The users this is made for do not all have a powerful computer, and the memory must not be the price of having many files.

## Decision

- A comparison reads both sides as a stream, in the order of the database, and drops at once the entries that are the same on both sides and agreed on. Only the differences are held.
- The planner does not change. It receives fewer entries, and must decide the same. For that, three more kinds of entries are held: all that a folder that is not the same on both sides holds, the names that differ from a difference by their case only, and the names this computer cannot hold.
- The number of entries agreed on is counted along the way, for the guard on deletions. The folders that hold both dropped and kept entries are noted, so that a list of deletions names the right places.
- Everything is held as before in a few rare cases: a folder above a choice of the user that is a path may have a new name (since 2027-01-02, a folder that is only gone no longer counts, unless the last name of a choice stands elsewhere), a share to read only holds a name in another case or follows single files, and the right to write was just given.
- What the program remembers of the folder is one block of bytes for each folder, with the names and not the paths.
- The buffers of the transfers are used again instead of made for each file.
- The former comparison stays in the code for the rare cases, and is the reference of the tests: on thousands of states made at random, both must give the same operations in the same order, the same deletions to confirm, the same problems and the same conflicts. Other tests fail when a comparison of two equal sides holds an entry, or when an entry of the folder takes more than 64 bytes.

## Alternatives Considered

### Ask .NET to collect after each comparison
- **Pros**: one line, and 183 MB at rest.
- **Cons**: the peak stays, and grows with the folder. The program stops for the time of the collection.
- **Why not**: it hides the waste instead of removing it, and the quality rules refuse it.

### Settings of the .NET collector
- **Pros**: no code.
- **Cons**: from 298 to 409 MB, for 319 without them.
- **Why not**: 7 % at best.

### Keep the list of the folder in the database too
- **Pros**: nothing in memory for each file.
- **Cons**: a write on the disk for each folder read again, and one more state that may be out of date after a power cut.
- **Why not**: the blocks take about 10 MB for 200,000 entries. The gain left is small for that risk.

### Write the planner as queries of the database
- **Pros**: no list at all, even for a first synchronisation.
- **Cons**: moves, renamed folders and folders in use would have to be written again.
- **Why not**: these rules keep files from being lost, and they have been tested for long. A smaller input keeps them as they are.

## Consequences

### Positive
- On the same 160,000 files, the whole application went from 319 to about 170 MB at rest, with a peak of 174 MB. Without its window, it went from 214 to 61 MB.
- A comparison that finds nothing holds nothing, whatever the size of the folder.

### Negative
- A first synchronisation still holds a plan of all the files, as all of them are to be sent.
- The full listing of the server, once a day, is still held whole: 236 MB at the peak and about 200 MB afterwards on the same folder. No longer true since ADR-0081.
- About 120 MB belong to the application itself, mostly to its display. They are not the subject of this record.

### Risks
- An entry dropped by mistake could hide a change, or make a folder look empty. The random states cover renamed, copied and deleted folders, files in place of folders, names in another case, names refused, choices of the user, other disks, power cuts and shares to read only.
