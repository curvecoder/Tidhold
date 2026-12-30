# ADR-0078: The end of a share leaves a trace

**Date**: 2026-12-30
**Status**: accepted
**Deciders**: the maintainer

## Context

The activity said that a folder had been shared, and nothing said when the share ended. A grantee read "shared with you" two
days after the share was gone, and only the log of the reverse proxy could tell what had happened. An entry has a single
share, so someone who stops "the old one" also takes back the rights given since. **Remove** acted in one click.

## Decision

`ShareEndRecorder` writes a line for the owner and for each account that can no longer open the share, with who acted. It
covers a share stopped, a person or a group removed, a shared entry deleted or found missing, and an owner whose account is
deleted. Someone who keeps access
through another right is told nothing. **Remove** asks first, and **Stop sharing** names everyone who loses access.

- The line is written after the change. A failed line is logged and never blocks or undoes the end of the share.
- What the owner did on purpose is written as read, without badge, push or digest. A deletion stays unread, because one of
  their computers may have made it by synchronising.
- `ShareEnd` marks an entry of the kind `FilesAdded`, as ADR 0076 did for refused changes: after a rollback, the previous
  release still shows its feed.
- Sharing the same entry again after its end is news again.

## Alternatives Considered

### Mark the first entry as ended
- **Pros**: no new line.
- **Cons**: says neither when, nor who, nor why, and an entry already read or sent is not seen again.
- **Why not**: the reason and the author are what was missing.

### Hide the first entry once the share is gone
- **Why not**: it removes the last trace instead of adding one.

## Consequences

### Positive
- A share never disappears without a line that names who ended it.

### Negative
- Sharing and stopping several times in a row writes a line each time.

### Risks
- A member removed from a group, or a group deleted, loses its shares without a line. The administrator acts on the group
  there, not on a share.
- Two changes of the same share at the very same moment may leave a line twice, or leave one out. Serialising them would
  hold every change of a share for a trace.
