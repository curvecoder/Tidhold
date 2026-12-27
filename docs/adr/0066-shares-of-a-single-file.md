# ADR-0066: Shares of a single file

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: the maintainer, who asked for it, and Claude for the design

## Context

ADR 0009 shares folders only and sends a single file through a public link. For someone who has an account, a public link
is less handy and less safe. Every file route works in a space whose root is a folder (`FileAccessPolicy`), and many of
them list, archive, search or follow what is below that root.

## Decision

- A share row may name a file (`IsFile`, set when it is created). Its space is the folder that holds the file, reduced to
  one entry: the grant carries the name of that entry (`OnlyEntry`).
- `FileAccessPolicy` refuses every other path of that space with the 404 of an unknown entry, whether it exists or not,
  so the names around the file cannot be probed.
- **The root of such a space is refused unless the caller asks for it by name** (`SpaceRoot.SingleEntry`). A route that
  reads a folder and was not written for these shares answers 404 instead of showing the folder of the owner. The
  listing, the WebDAV listing and the search ask for it, and read the one entry only.
- Read opens and downloads, with the preview, the versions list and WebDAV. Write replaces the content and restores a
  version. Nobody renames, moves or deletes the file through the share: that is refused as it is for the root of a
  shared folder. Manage changes the grants.
- A file that comes to the path of a share whose file is gone never inherits it, as for folders.
- `/dav-shares/` shows the share as a folder that holds the file, under the usual name.
- `/dav-sync` opens no share at all, of a file or of a folder, until lot T72.
- The owner's feed says that the file was changed, not that a file was added. It is a mark on the existing kind of entry: a
  new kind would break the feed of the previous release after a rollback, which keeps the database.
- A share is asked again when the body of an upload has arrived, and before a version is restored: a right taken back, or a
  file moved or replaced meanwhile, refuses the write. This holds for shares of a folder too.

## Alternatives Considered

### The file as the root of the space, with an empty path
- **Cons**: every route takes an empty path for a folder, and WebDAV clients cannot map a drive to a file.
- **Why not**: each route would need its own exception.

### A folder made for each shared file
- **Cons**: the file would leave its place in the owner's home, or exist twice.
- **Why not**: the owner keeps one file where they put it.

## Consequences

### Positive
- A route added later is closed for these shares until someone writes what it shows, which the authorization matrix tries.

### Negative
- A program that saves by writing a second file and renaming it, as some office suites do on a drive, cannot save into
  such a share: nothing can be created beside the file. Saving in place, the editor of Tidhold and **Replace the file**
  work. Sharing the folder is the answer for the others.
- A file removed outside Tidhold, then put back there, keeps the share of its path until something is uploaded to it.

- The owner may lose the share without wanting it: a program of theirs that saves on a drive by deleting the file and
  renaming another to its name ends it, as it ends a public link to that file. The guide says so.
- A guest who may write can work out how much of the owner's quota is left, by trying sizes. Shares of a folder allow it too.

### Risks
- A new caller that asks for `SpaceRoot.SingleEntry` and lists the folder would show what is around the file. The name
  and its documentation say so, and `SingleFileShareTests` cover the callers of today.
