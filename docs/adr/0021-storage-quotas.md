# ADR-0021: Storage quota per user, counted from the home and the trash

**Date**: 2026-12-20
**Status**: accepted
**Deciders**: maintainer

## Context

Several people share one disk. Without a limit one of them can fill it, and the minimum free space of ADR 0008 then
refuses every upload for everyone. An administrator needs a default limit and a different limit for some accounts. Walking a
home to measure it on every upload would cost too much when a folder of thousands of files is sent.

## Decision

`Tidhold:Quotas:DefaultBytes` is the limit of accounts that have none of their own (0: no limit). An administrator sets
`TidholdUser.QuotaBytes` per account: none (the default), 0 (no limit) or a number of bytes. The usage of an account is
the size of its home, links inside not followed, plus the sizes of its trash entries. It is kept in memory per account
for `Tidhold:Quotas:UsageCacheDuration` and raised by each accepted upload. Deletes do not lower it, since they only move
files to the trash, so a cached value is never below the real one. Deleting trash entries for good drops the cached value,
so the next check measures. One account is measured once at a time, and a measure stops when its request ends. An upload
reserves its length against the limit until it ends, so uploads running at once cannot use the same room twice, and is
refused with 507 when the usage plus the reservations goes over. A body without length reserves nothing and is counted
while it arrives against what was left when it started. A replaced file counts only the difference. An upload in a share
counts against the owner of the share. Limits go up to 2^53 bytes, the largest whole number the interface reads exactly.
The account page and the administration show the usage.

Added on 2026-12-30: the parts an unfinished upload has already brought (ADR 0059) count in the usage, and each new part is checked
against what is left. Before, they counted only against other uploads in parts, so an account could hold up to about twice its
limit for the lifetime of these uploads. A part that no longer fits is refused with 507, and those already received stay for another
try. An upload that replaces a file may still use the size of that file on top of the limit until it ends.
While its last step runs, a few milliseconds, a file sent in parts counts twice: another upload that would just fit is refused and tried again.

## Alternatives Considered

### A usage column updated on every change
- **Pros**: instant reads, no walk.
- **Cons**: every write path (upload, replace, delete, restore, purge, move, files changed on the disk by the operator)
  must keep it right, and one miss drifts for ever.
- **Why not**: the cache that is only ever too high, checked again before a refusal, cannot refuse wrongly.

### File system quotas
- **Pros**: enforced by the kernel.
- **Cons**: need one Unix account or project id per user and root setup on every disk. Not on Windows.
- **Why not**: Tidhold runs as one service account and must stay simple to install.

## Consequences

### Positive
- A user cannot fill the disk. The limit and the usage are visible to the user and the administrator.

### Negative
- Uploads running at the same moment are each checked against the usage before them, so together they can pass the limit
  by up to one batch of files.
- Showing the usage of every account in the administration walks the homes whose cached value expired.

### Risks
- Files added on the disk outside Tidhold are counted only after the cache expires.
- Several bodies without length sent at once can each fill what was left, so an account can go over its limit by that
  much. The interface always sends the length.
- The administration list measures every account whose cached usage expired, one after the other, while it answers.

## Note (T69 and T70)

- What a replaced file frees is counted once the file is really replaced, and not when it is kept as a version.
- An upload in several parts counts when it ends, and the parts on the disk do not. They are bounded by the uploads one account may leave open.
- Copies made through WebDAV are checked again once their size is known.
