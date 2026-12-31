# ADR-0079: The first synchronisation of a folder that holds files, and many conflicts

**Date**: 2026-12-31
**Status**: accepted
**Deciders**: the maintainer

## Context

A second computer was linked to a folder it already held as an older copy. With nothing agreed on yet, every file that
differed was kept twice, and every file the server no longer had was sent back. Hundreds of conflicts had to be settled one
by one. The progress counted the size of files that were only compared, and announced several times what was to be copied.
When another tool copied `.tidhold-sync` from one computer to the other, the page only said that the folder was not found.

## Decision

- **Who is right at first.** Whoever links a folder chooses between keeping both versions, as before and by default, and
  "Tidhold is right": a file that differs is replaced by the one of the server. The choice is a fact of the state database,
  so that a restart does not lose it. It only covers files nothing was ever agreed on, and ends with the first plan that ran
  to its end, even if some files failed: those are kept twice later.
- **Files only this computer has.** Nothing is done before the user answers, with their number and their size in front of
  them: send them, or put them in the trash. The question uses the path of the deletions that wait (ADR 0063), and an answer
  is only good for the files that were announced.
- **Trash.** Whatever is replaced or removed goes to the trash of the computer, for the usual time.
- **Conflicts at once.** All of them, or those of one linked folder, are settled by one choice: the current version, the
  other one, or both. A confirmation gives the number. A file that changed meanwhile is left and told. "Both" leaves the
  files as they are and no longer lists them, with the list of what the user ignores (ADR 0070).
- **Progress.** Files to compare are counted apart from files to copy. One that turns out to differ joins those to copy.
- **Folder of another computer.** An identity that is there but is not the expected one has its own state. The user may take
  the folder back: it gets the expected identity again, and what both sides agreed on is only kept where the folder still
  holds it, as after a restored backup. Nothing is deleted for it.

## Alternatives Considered

### Replace and remove without a question
- **Why not**: a wrong folder chosen in the dialog would empty the computer.

### Let the computer be right
- **Cons**: an old copy would replace newer files for everyone.
- **Why not**: the versions of the server would fill up, and nobody asked for it.

## Consequences

### Positive
- An old copy is brought up to date without a conflict, and nothing leaves the disk before the trash is emptied.

### Negative
- The first round of such a folder waits for an answer when the computer has files of its own.

### Risks
- The trash needs room for what is replaced until it is cleaned.
- Many conflicts at once: the files are compared with what they were when the user was asked. One that changed stays, with all
  its copies, or an older copy could take the place of the original. Copies are put in order by the time in their name, which
  is the local one of the computer: two computers in different time zones may be put in the wrong order. The others are in the
  trash.
- A file that cannot be read during the first comparison, because a program holds it, is not in the question. It is sent, or
  kept twice, once it can be read. Waiting for it would leave the folder in its first comparison for as long as it is held.
