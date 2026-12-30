# ADR-0020: Account deletion sets the files aside until an administrator removes them

**Date**: 2026-12-20
**Status**: accepted
**Deciders**: maintainer

## Context

An administrator must be able to delete an account (a family member who leaves, a test account). Deleting the files at the
same moment is the step that cannot be undone, and an administrator may want to hand them over first. ADR 0008 already
reserved a `deleted` folder per storage location for this. The account's rows (home, shares, links, trash entries, group
memberships, passkeys, home moves) all cascade from the user row.

## Decision

`DELETE /api/admin/users/{id}` blocks writes to the home (the leases of ADR 0013, where each block is counted, so a move and a
deletion of the same home do not lift each other's), measures the home and trash, then, in one transaction, records a
`DeletedAccount` row (user name, display name, location of the home, size, who and when) and deletes the user, whose rows
cascade. Only then are the home folder renamed to `<location>/deleted/<record>/home` and the user's trash folder of each
location to `<that location>/deleted/<record>/trash`. The database goes first because the renames can be replayed and the
rows cannot: a stop or a refused rename leaves the entry with the files in their place, and removing the entry finishes
the renames before deleting. It is refused on the administrator's own account, while a move of the home is queued or
running (checked again once writes are blocked), when the home's location cannot be reached, and when part of the trash is
on a location that cannot be reached. The administration lists deleted accounts. Both the deletion and
the removal ask for the password again (ADR 0068). Removing one is refused while any
location cannot be reached, then deletes `deleted/<record>` on every location, links inside not followed, then the row. A
location cannot be removed while it holds the home or files of a deleted account, or while it cannot be reached and
deleted accounts remain.

## Alternatives Considered

### Delete the files with the account
- **Pros**: no second step, no disk space kept.
- **Cons**: one click destroys a person's files with no way back.
- **Why not**: the roadmap asks for the home to be kept until an administrator removes it.

### Disable instead of delete
- **Pros**: already exists.
- **Cons**: the user name stays taken, shares and links stay in the database, and nothing frees the disk.
- **Why not**: disabling stays the reversible choice. Deletion is for accounts that will not come back.

## Consequences

### Positive
- Files survive an account deletion until an administrator removes them, and stay readable on the disk under
  `deleted/<record>/home` for the operator.
- The user name becomes free. A new account with the same name gets a new id and an empty home.

### Negative
- Shares, public links and trash entries of the account are gone at once. Restoring an account is not built.
- Deleting an account, or removing its files, waits until every location that may hold them can be reached.

### Risks
- A stop between the transaction and the renames leaves the files under `homes/<old id>` and `trash/<old id>` until an
  administrator removes the deleted account. Nothing can reach them meanwhile, since the account and its home row are gone.
- Someone with access to the server's disk could swap a folder for a link between the link check and the delete. Tidhold
  does not guard against an operator-level attacker. Links inside the tree are never followed either way.
