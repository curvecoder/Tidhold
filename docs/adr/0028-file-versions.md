# ADR-0028: Earlier versions of a replaced file, kept in the trash folders

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

A replaced file was gone for good. WebDAV keeps the last write when two devices change the same file, an upload with
**Replace** can overwrite the wrong file, and a device infected by ransomware rewrites every synchronised file. The
trash (ADR 0019) covers deletes only. The server must keep what a replace removed, for a set time, without a second
copy of every file and without letting versions grow past the owner's quota.

## Decision

When a file is replaced (upload with **Replace**, WebDAV `PUT`, restoring a version), the previous content is moved,
not copied, into `trash/<owner>/<version id>/content` on the same storage location, and a `FileVersions` row records
its owner, path, size, dates and who replaced it. Versions follow the file when it is moved or renamed, count in the
owner's quota, are deleted with their file, and are purged by the trash worker after `Tidhold:Versions:RetentionDays`; at most
`Tidhold:Versions:MaximumPerFile` are kept per file. Reading the file lists and downloads its versions; writing it
restores (the current content becomes a version) or deletes them. A version that does not fit in the quota is not
kept, and the replace still succeeds.

## Alternatives Considered

### Copy-on-write in a separate versions folder per location
- **Pros**: versions apart from the trash.
- **Cons**: a second folder to create, check on removal of a location, move on account deletion and purge.
- **Why not**: the trash folder already has all of that (ADRs 0019, 0021); versions reuse it.

### Refuse the replace when the version does not fit
- **Pros**: no content is ever lost without a version.
- **Cons**: a nearly full account could no longer save a file it edits, from a phone or a mounted drive.
- **Why not**: saving the new content matters more than keeping the old one; the log records each version not kept.

### Keep versions only for files edited through WebDAV
- **Pros**: fewer versions.
- **Cons**: an upload with **Replace** is the most common mistake to undo.
- **Why not**: every replace goes through the same path.

## Consequences

### Positive
- A replace is a rename on the same disk: no copy, no extra time for large files.
- Account deletion, removal of a location and the purge handle versions with the trash, without new rules.
- The quota stays the single limit of an account.

### Negative
- Versions keep using space until they expire; the administrator can lower the retention or switch versions off.
- Deleting a file deletes its versions, so that a new file of the same name, which another user may read, never shows
  them; the trash keeps the last content of the deleted file.

### Risks
- A version could be reached by guessing its id: every route finds it through the existing file it belongs to, with the
  access that file gives, and answers 404 otherwise.
- Two replaces of one file at once would see the path empty in between and lose one another's content: a gate in the
  process lets one replace or restore of a file run at a time.
