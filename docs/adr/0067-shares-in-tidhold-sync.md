# ADR-0067: Folders and files shared by others in Tidhold Sync

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: maintainer

## Context

Tidhold Sync keeps a copy of the user's own files only (ADR 0059). A folder shared by someone else can be opened in the
browser or as a network drive, not synchronised. The owner may give the right to read or to write, change it, rename the
folder, or take the share back at any time. None of this may delete files on the computer of the person it was shared with.

## Decision

**A link names its share by its id.** The name shown, "folder (owner)", changes with the folder and with the owner. The id
does not.

- `GET /dav-sync/shares` lists what is shared with the account: id, name, owner, right, and whether it is one file.
- `/dav-sync/shares/<id>/` has the reading routes of the home: `space`, `tree`, `changes`, `entry` and `events`. The id is in
  the path, not in the query: a server of an earlier version ignores a query it does not know, and would answer with the
  user's own files in place of the share. After a rollback, that would replace one folder with another on the computer.
- `/dav-shares/<id>/` opens the same share as `/dav-shares/<name>/`, to write. A name always ends with the owner in
  brackets, so an id is never the name of another share.
- An app password limited to a folder sees no share, as on a network drive (ADR 0044).
- What identifies the space of a share is its id, not its path: a folder renamed by its owner is the same space.
- The streams of a share count for the account that listens, not for its owner. A guest must not use up the owner's places.
- A share of one file tells of that file alone: neither a listing, nor the changes, nor a signal tells of its neighbours.
- Files are sent to a share in one piece. Unfinished uploads count against the owner, and a guest could use up all their
  places. A large file that is cut starts again.

**The right is asked at each round.** It is part of the answer to `space`. When a read-only share becomes writable, what the
guest had changed on their computer is sent. The guide says so.

**A read-only share only receives.**

- A file changed on the computer is not sent. The server's version comes beside it only when that one changes too, as for
  any conflict, so nothing written on the computer is lost.
- A file added on the computer stays there, and one deleted there comes back.
- The application says that the folder is read-only, and lists the files that differ.

- A file deleted there while the folder was read-only is not a deletion once the right to write is given: what is missing
  then is downloaded again, not deleted for the owner.
- On Windows, a name whose case alone was changed there is the owner's entry under its own name.

**A share taken back stops its link.** The state is "no longer shared with you". Nothing is deleted on the computer, and the
other folders go on. If the share comes back under the same id, the link goes on. Otherwise the user removes it.

**A link to a share is kept in a `.share` file, not in a `.json` one.** A version from before the shares reads the `.json`
files. It would ignore the share, take the link for one of all the user's files, and mix them with those of someone else.
After going back to such a version, these links are simply not there.

**A shared file follows ADR 0066.** Nothing but that file is sent: the second version of a conflict stays on the computer. The link follows that one file. If its owner gives it another name, the link stops and
says so rather than taking it for a deletion.

## Alternatives Considered

### Showing the shares as folders among the user's own files
- **Pros**: nothing to choose, one link for everything.
- **Cons**: a share taken back looks like a deleted folder, and rights differ from one folder to the next in the same link.
- **Why not**: the most dangerous case, a deletion that is not one, would be the ordinary case.

### Naming the share as on a network drive
- **Pros**: nothing to add on the server.
- **Cons**: the name changes when the owner renames the folder or changes their display name.
- **Why not**: the link would stop for a change that concerns nobody.

### Putting back the server's version of a file changed in a read-only share
- **Pros**: both sides are always the same.
- **Cons**: it erases what the user wrote.
- **Why not**: Tidhold Sync never discards a content known to one side only (ADR 0059).

## Consequences

### Positive
- The folder of a family or of an association is on every computer, offline included.
- One rule for access: the synchronisation goes through the same access point as the browser.

### Negative
- A read-only folder may differ from the server for as long as the user keeps their changes.
- An older server answers the list of shares with the page of its site, as for any address it does not know. The application
  then offers none.
- A guest who synchronises can tell from the cursor how many changes the owner makes, in all their files and not only in the
  share. It says neither which files nor what changed.
- A large file sent to a share starts again after a cut.

### Risks
- A right lowered during a round: the server refuses the write, and the next round knows the new right.
- The space used counts for the owner. When it is full, the guest sees the refusal among the files to check.
