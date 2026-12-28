# ADR-0070: Files left alone, shown in a tree

**Date**: 2026-12-28
**Status**: accepted
**Deciders**: maintainer

## Context

The page of things to check listed every file left alone (a link, a refused name, a file in use) one by one, with its reason and nothing to do about it. A real folder gave 277 of them, 172 being links in the build folders of a few projects. The first page said that nothing changed until the user chose, where there was no choice to make. The count never went down.

## Decision

- The files left alone are shown in a tree of folders, with the number of files below each. A folder that only holds another one is shown with it on one line. Folders are closed at first, since one may hold thousands of files. What the user opened and ticked stays so when a round ends.
- Each line has a check box. Ticking a folder ticks what it holds. Ticking every file shown in a folder does not tick the folder, which also holds files that go well.
- **Exclude** makes a filter of ADR 0069 for each ticked line: the path of the folder, or the path of the file. The list is shown first and the user confirms, since a folder goes with its healthy files too. The question about what Tidhold still holds follows, as in the page of the folders.
- What is left alone may be a folder with nothing shown below it: a link that took its place, or one that cannot be read. The filter is of the kind Tidhold knows for that path, and of both kinds when it knows none. A filter of files alone would let the folder go once it is back, and its copy in Tidhold could be deleted.
- A filter leaves the case aside. When it would also match another entry Tidhold holds, such as `README.txt` for `Readme.txt`, the page refuses to exclude the file and offers to ignore it.
- The name of a file may be refused because of a letter nobody can see or type. The filter is made from the path itself, with `?` for each such letter, and not read as a text the user would have typed.
- **Ignore** only stops telling the user. The link keeps the path and the reason. A file left alone later for another reason is told of again. Once a complete round no longer leaves it alone, it is not ignored any more, so that a later trouble is told of. The reason is kept as a text, so that a version that does not know it still reads the link. The number of ignored files stays on the page, with a button to show them again.
- The files left out may take an hour to go to the trash of Tidhold. Meanwhile the user can pause a link or leave out more. Only what could synchronise those files again waits, since their deletion would reach the computer. An exclusion under way is shown.
- After an exclusion, the other files left alone stay on the page while the link compares everything again, which may take long.
- The first page says that nothing changes until the user decides only when a conflict or deletions wait. Otherwise it says that files are not synchronised.
- A link changes its choices and its ignored files under one lock with the round, which may add choices of its own.
- A link that follows a few files by name has no filters: its files can be ignored, not excluded.

## Alternatives Considered

### Groups by reason
- **Pros**: one line for 172 links.
- **Cons**: the files of one reason lie in many folders, and what the user wants to leave out is a folder.
- **Why not**: the maintainer asked for the tree, where the useful choice is one tick away.

### Leave links out by themselves
- **Pros**: nothing to tell.
- **Cons**: the user believes that a link was synchronised.
- **Why not**: silence about a file that is not saved is what this page is there to prevent.

## Consequences

### Positive
- Hundreds of files are settled with one tick.
- The count only holds what the user has not settled yet.

### Negative
- Excluding a folder has both sides compared again.

### Risks
- A user may ignore a file that matters. The page keeps the number of ignored files and shows them again on request.
