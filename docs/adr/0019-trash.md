# ADR-0019: Trash beside the homes, one row per deleted entry

**Date**: 2026-12-20
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Deleting a file or folder was final. Users need to undo a mistake, including one made by someone they shared a folder with.
The trash must not open a way out of the homes, must survive a restart half-way through a delete, and must stay cheap: a
delete of a large folder cannot copy it. Homes can live on several storage locations and move between them (ADR 0013).

## Decision

A delete moves the entry, by a rename on the same disk, to `<location>/trash/<owner>/<item>/<name>` of the location that
holds the owner's home, and records a `TrashItem` row (owner, who deleted it, original path, name, kind, size, location,
date). Entries deleted in a share go to the owner's trash. Only the owner sees, restores or deletes their trash. Shares and
public links of a deleted entry are removed once the entry is in the trash, so a refused delete keeps them, and are not
brought back by a restore. A restore goes to the owner's home only, never into a share. A restore puts the entry
back at its path, creating the missing folders and adding " (2)", " (3)"… to the name when it is taken. A background worker
deletes the entries older than `Tidhold:Trash:RetentionDays`. "Empty trash" and "Delete forever" do it at once.

The row is written before the rename and removed if the rename fails. The size of a folder is measured after the rename, so
the delete stays a single rename. A permanent delete removes the files before the row. A restore removes the row before the
emptied folder. Links inside a deleted folder are removed without being followed, and the trash is never used through a link
at `trash` or `trash/<owner>`. At start the worker removes the restore copies and the entry folders without a row, only in
owner folders named after an existing user and never through a link, so a `trash` folder that was on a disk before Tidhold
keeps its content. Its hourly pass reads only the expired rows, in batches of `Tidhold:Trash:PurgeBatchSize`. A restore or a
delete of a row whose files are gone drops it. After a home move the trash stays in the old location: a restore from
there copies the entry with a read-back check (the copier of ADR 0013) instead of renaming it, and a location that still
holds trash cannot be removed.

Added on 2026-12-28 (T80): the list says when it stops at its limit, and takes a filter. The filter reads the rows of the
whole trash one by one, with the comparison of the file search (ADR 0030), since SQLite does not leave accents aside. It
looks at names, or at original paths when it holds a "/". It does not look inside a deleted folder, which is one row. The
interface hides "Empty trash" while a filter is active, because that button deletes everything.

## Alternatives Considered

### A hidden folder inside the home
- **Pros**: moves with the home. Counted by a quota without extra work.
- **Cons**: a reserved name inside the user's own space, which every path check, listing, archive, share and link would have
  to refuse.
- **Why not**: one forgotten check would expose or overwrite the trash. The location level keeps it out of reach of paths.

### Copy to the trash, or keep a row and mark the file
- **Pros**: no change of path.
- **Cons**: a copy costs the size of the folder. Marking files needs every reader to skip them.
- **Why not**: a rename is instant and leaves the home exactly as the user sees it.

## Consequences

### Positive
- A delete is as fast as before and can be undone for the retention period.
- Paths and access rules are unchanged: the trash is never reachable through a file path.

### Negative
- Trash takes disk space until it is emptied or expires. Quotas (T15) will have to count it from the rows.
- A restore after a home move copies the entry, which takes time for a large folder.
- Shares and links of a restored entry must be created again.

### Risks
- A crash between the rename and the end of the request leaves a row with its files, which is a correct trash entry. A crash
  before the rename leaves a row without files, dropped when it is restored, deleted or expires.
