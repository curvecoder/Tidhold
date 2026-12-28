# ADR-0071: A lighter search for changes in Tidhold Sync

**Date**: 2026-12-28
**Status**: accepted
**Deciders**: maintainer

## Context

Each change signalled by the system made Tidhold Sync read the whole folder and compare it with everything Tidhold holds. On a real folder of 273,000 files that never stops changing, a comparison took place every 28 seconds and kept one core busy all day. It also went on while deletions waited for the user, although nothing could be done before the answer.

## Decision

- What the folder holds is kept in memory. The watch of the system says which places changed, and only those are read again. A folder that was made, renamed or deleted is read with all it holds.
- The whole folder is read at the first comparison, every `FullScanInterval`, when the user asks for a synchronisation, when the watch lost signals or was set up again, when the filters or the mounted disks changed, after an interrupted synchronisation or a restored backup, and after any failure. Without a watch, every comparison reads it all, as before. A disk of the network is not trusted to tell of everything, and is read each time too. A folder that could not be read is tried again each time.
- What the synchronisation changed itself is read again at the next comparison, whether the system told of it or not.
- When the server tells nothing new, and both sides hold what they agreed on at every changed place and everywhere the last operations went, the comparison ends there with the result of the one before. The usual case is the round that follows a download or an upload. While deletions wait or files are left alone, any change is worth a comparison, since it may have settled them.
- In all the other cases the comparison itself stays complete. Moves, folders in use and the guard on deletions need to see everything.
- After a comparison, the synchronisation rests for `RestFactor` times what it took. The rest doubles while changes never stop, up to `MaximumRest`. The user's own requests and answers do not wait.
- While deletions wait for an answer, changes start nothing. The regular comparison of `RoundInterval` still takes place, since the files may come back and end the question.
- A link reads its target only for the entries the system marks as links. Asking it of every file opened them one by one, and took most of the time.
- The limits of the deletions made without asking can be changed in the settings of the application. A higher limit also applies to the deletions that already wait.

### A disk that goes away during a round (added on 2026-12-28)

A blind review found that a disk pulled out during a round could lose its last writes while the database, on another disk,
kept that they were made. An older version put back by the disk was then sent over the newer one of the server. A round now
writes its mark in the folder even when it fails. When the folder is gone at its end, the state becomes as doubtful as after
a power cut: nothing is deleted at the next round, and both versions of a file that differs are kept.

## Alternatives Considered

### Compare only the changed files too
- **Pros**: a change would cost almost nothing, whatever the size of the folder.
- **Cons**: a file moved to another folder would look like a deletion and an addition, and the guard on deletions would count only a part of them.
- **Why not**: a mistake there loses files. The rest between comparisons keeps the cost low.

### Trust the watch alone, without regular full readings
- **Pros**: no complete reading once the program runs.
- **Cons**: the systems do not promise to tell of everything, above all on network disks.
- **Why not**: a change missed would never be sent.

## Consequences

### Positive
- A large folder that changes all the time no longer keeps a core busy.
- The settings let the user choose between speed and quiet.

### Negative
- A change in a large, busy folder may be sent up to a minute later than before.
- The list of the folder stays in memory.

### Risks
- What is kept could differ from the disk. Random changes made in tests compare it with a complete reading, and the complete reading of each hour corrects what would remain.
