# ADR-0009: Shares between users and groups

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: Claude, under the maintainer's standing approval to chain the roadmap lots

## Context

Lot T5 lets a user give other accounts and groups access to a folder of their home, with three rights: read, write and
manage. ADR 0008 makes `FileAccessPolicy` the only way to a path on disk and warns that paths compare case-sensitively,
so access must never be granted by comparing path strings on a disk that ignores case. Shared folders also move: their
owner renames them, and a member with write access may move a folder that holds another share.

## Decision

- A share is a row naming a folder of its owner's home (`OwnerId`, `Path` relative to the home, composed form) and its
  grants. A grant names exactly one user or one group, enforced by a check constraint, and one right: read (list and
  download), write (also upload, create, rename, move, delete inside), manage (also change the grants, up to manage).
  Only the owner deletes a share. Folders are shared, not single files: a single file goes through a public link (T6).
  [ADR 0066](0066-shares-of-a-single-file.md) has since added shares of a single file.
- Every file route takes an optional `share` id. `FileAccessPolicy` resolves it: the owner, or the highest right among
  the user's own grant and the grants of their groups. The share's folder, inside the owner's home, becomes the root of
  the space, so `RelativePath` and the link checks of ADR 0008 apply unchanged. Access is decided by ids in the database,
  never by comparing paths.
- An unknown share, a share the user holds no grant on, a share whose owner is disabled and a share whose folder is gone
  all answer 404, so ids cannot be probed. A right too low answers 403.
- A move stays inside one space. Moving between a share and a home would hand data to another owner without saying so.
  The root of a share cannot be moved or deleted through the share.
- When a folder of a home is moved or deleted, through any space, the shares at or below it follow: their path is
  rewritten, or they are removed. Matching uses the file system's comparison (ignoring case on Windows), in one place.
- Users find people to share with through a directory search that needs a few characters and returns a bounded number
  of active users and groups. Both limits are settings. The full account list stays with administrators. A display
  name matches by its start and a sign-in name only whole. Sign-in names are never returned. Only the caller's own
  groups are found. Searches are counted per user (a setting), inside the route because rate limiting runs before
  authentication.
- The owner changes any right. A manager gives rights up to manage and changes or takes back rights below manage, but
  never their own, so that leaving a group still removes their access. Managers see the share's name, not where it
  sits in the owner's home. Grants to a disabled account are accepted like any other, so the route does not tell which
  accounts are disabled. Groups must be the caller's own.
- A share is tied to a path. A share still naming a path where Tidhold creates a folder, or moves one to, belongs to a
  folder that is gone (removed outside Tidhold, or a follow-up that failed): it is removed first, so the new folder
  never inherits old grants. A delete removes the shares before the files.

## Alternatives Considered

### Shares keyed by a folder id stored on disk (extended attribute or marker file)
- **Pros**: survives moves made outside Tidhold.
- **Cons**: extended attributes are not portable to SMB or exFAT. A marker file shows up in listings and can be copied.
- **Why not**: Tidhold is the only writer of homes (ADR 0008). Updating paths on move is simpler and portable.

### Grantee as one polymorphic column (kind + id)
- **Pros**: one index.
- **Cons**: no foreign key, so deleting a user or group leaves grants pointing nowhere.
- **Why not**: two nullable foreign keys with a check constraint give cascades for free.

### Listing every account to every user
- **Pros**: simplest picker.
- **Cons**: leaks the member list of an instance shared by several families.
- **Why not**: a search with a minimum length keeps the picker usable and the directory private.

## Consequences

### Positive
- One access point still decides every file request. Shares add a space, not a second path to the disk.
- Deleting a user or a group removes their grants through cascades.

### Negative
- A folder moved outside Tidhold (directly on the disk) leaves its share pointing at a missing folder, which answers 404
  until the owner shares it again.
- Moving between spaces needs a download and an upload.

### Risks
- A grantee with write access can delete the content of a share. The recycle bin lot will soften this. The interface
  asks for confirmation and says the folder belongs to someone else.
