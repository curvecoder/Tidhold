# ADR-0073: Send and receive what changed at once

**Date**: 2026-12-29
**Status**: accepted
**Deciders**: maintainer

## Context

Since ADR 0071, only the places that changed are read again, but both sides are still compared whole before anything moves. On a folder of 163,000 files, a new file waited 57 seconds for the end of the rest between two comparisons. The user expects a file to leave a few seconds after it is written. The same comparison held every list in memory twice over, and took most of its time to apply the filters.

## Decision

- A round is either direct or complete. A direct round looks only at the entries that changed on either side, and sends or receives the new and the modified ones. A complete round may compare both sides whole, as before.
- An entry that one side lost is never handled by a direct round. It may have moved, and only a comparison finds its new place and counts the deletions. While one waits, nothing new is sent or received either: a file that moved would arrive as a new one and lose its versions, its shares and its links. Modified files still go.
- What both sides changed, a file that took the place of a folder, a name that this computer cannot hold and the choices of the user that follow a renamed folder are left to a comparison too. So is everything in a share to read only, and in a link that follows single files.
- Signals of the system and of the server start direct rounds, at most `MaximumDirectRest` apart. A comparison runs when a direct round needs one, after the rest of ADR 0071. Every `RoundInterval`, a complete round tries again what is unfinished, and every `FullScanInterval` the whole folder is read and compared. The first round, the user's requests and answers, and the round after a failure are complete.
- A file that changes again soon after it was sent waits longer each time, up to `MaximumRest`, without holding the others back. A journal that grows often is not sent every few seconds. A file that is being written is never sent, whatever the pace.
- The system tells of the two halves of a move one after the other. Before a new file is sent, one that both sides knew with the same size and date is looked for on the disk. If it is gone, the comparison decides.
- What failed is tried again once it changes, or at the next comparison. After a refusal of the server, changes start nothing before the regular delay: a refused password tried at each change would look like an attack.
- A comparison reads each list once, uses the same texts for the three of them and looks at each folder once for the filters.

## Alternatives Considered

### Compare more often
- **Pros**: no second way to find what to do.
- **Cons**: a comparison costs seconds of processor on a large folder, however small the change.
- **Why not**: it is what ADR 0071 removed.

### Handle moves and deletions at once too
- **Pros**: everything would arrive within seconds.
- **Cons**: the signals of a move come in several parts, and a deletion of thousands of files too. The guard on deletions would count only the first ones.
- **Why not**: a mistake there loses files.

### Give memory back with settings of the .NET collector
- **Pros**: no code.
- **Cons**: measured on 163,000 files, none of them lowered the memory by more than a tenth.
- **Why not**: no gain worth a setting. Asking for a collection by hand is refused by the quality rules.

## Consequences

### Positive
- A new or modified file is sent or received within seconds, whatever the size of the folder.
- On the 163,000 files, one comparison went from 8.1 to 3.1 seconds, its lists from 216 to 117 MB and the memory kept after it from 246 to 158 MB.

### Negative
- Moves and deletions still wait up to `MaximumRest`, and hold new files back meanwhile.
- A file left out by its path that keeps changing asks for a comparison each time, since nothing tells it from one that follows a renamed folder.
- The memory still grows with the number of files followed: about 60 MB for the list of 163,000.

### Risks
- A direct round could miss what a comparison would see. Random changes on two folders, interrupted at random, mix both kinds of rounds in the tests and must end with the same files everywhere and nothing lost.
