# ADR-0029: WebDAV on shared folders, and locks that hold

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

WebDAV (ADR 0027) opened the home only: a folder shared with the user could be used in the web interface, not on a
mounted drive. Locks were announced but not enforced, so a laptop and a phone saving the same document at once kept
the last write, and the web interface could replace a file a desktop application had open. Finder, Windows and Office
take a lock before they write and expect others to respect it.

## Decision

Shared folders are served below `/dav-shares/`: the root lists the folders shared with the user, named
`<folder> (<owner>)`, and each one is served by the
same handlers as the home, in the share's space and with the right it gives. A `Destination` in another WebDAV folder
answers 502, so a move never crosses from a share to the home. A mapped drive keeps the name, so a name never comes to
open another share: the start of the share id is added when two names would be the same and always when another account
has the owner's display name, and a slash of the display name becomes a dash.

Locks are kept in memory by `FileLockStore`, keyed by the owner's home path, so a lock taken through a share holds in
the home and the other way round. Any write resolved through `FileRequestResolver` (WebDAV and the web interface
alike) answers 423 while another client's lock covers the entry. Deleting, moving or overwriting is also refused while a
lock is below the entry. Sharing and creating a link write nothing and ignore locks. The holder writes by sending its
token in the `If` header. A lock lasts `Tidhold:Dav:LockTimeout`, is renewed by a `LOCK` without body, is released by its
account or by the owner of the files (who may break the lock of someone they shared them with), and goes when its entry
is moved or deleted. The locks other accounts hold in a shared folder go when one of its rights is taken back or lowered
to reading, or when the folder stops being shared. An account holds at most `Tidhold:Dav:MaximumLocksPerAccount` locks.

## Alternatives Considered

### Shares mounted inside the home, under a `Shared` folder
- **Pros**: one URL to mount.
- **Cons**: a folder of the home that is not on its disk. Quotas, moves, the trash and versions would all need to
  tell it apart.
- **Why not**: a separate root keeps the home and each share in their own space, as the API already does.

### Locks stored in the database
- **Pros**: they survive a restart.
- **Cons**: a write and a cleanup on every lock and renewal, for a state clients renew every few minutes.
- **Why not**: after a restart clients take their locks again before they write. Losing them for that moment is the
  same as a lock that expired.

## Consequences

### Positive
- A family member mounts what was shared with them as well as their own files.
- Two devices cannot write over each other's open document, and the web interface tells why a file cannot be changed.

### Negative
- A restart drops every lock. A client that writes without taking a lock again is not stopped.
- A lock taken by a client that crashed blocks the entry until it expires.

### Risks
- A user could block another one's file with a lock: only accounts that may write the entry can lock it, the owner can
  release it, and taking back the right drops it.
- The check and the write are not atomic: a lock taken between them does not stop that write, as before locks existed.
- A lock of depth 0 on a folder does not stop another client from adding or removing entries in it, which RFC 4918
  would. Windows and macOS lock files, not folders, so this is left as it is.
- Unbounded locks could fill memory: each account is capped, and expired locks are dropped at every use of the store.

## Note (T70)

- A move or a copy is checked in full before the destination it replaces goes to the trash.
- The locks an entry has are listed by `PROPFIND`, for the clients that look before they write.
- The free space of an account is not told in the folders it shares.
- An `If` header that only names expired locks still writes, where the standard answers 412. Locks are kept in memory, so a restart of the server would otherwise keep an open Office document from being saved. The version it replaces is kept.
- `Not`, tagged lists and entity tags of `If` are not read.
