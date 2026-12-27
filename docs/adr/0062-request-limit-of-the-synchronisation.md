# ADR 0062: A request limit apart for the synchronisation

**Date**: 2026-12-27
**Status**: accepted. Extends ADR 0024 and ADR 0059
**Deciders**: maintainer, Claude

## Context

Tidhold counts the requests of a signed-in user against the account, 300 per minute by default. Tidhold Sync sends at least
one request per file. The first trial on a folder of 180 000 files, thousands of them tiny, used up that limit within
seconds. The browser of the same person was then refused too, and showed an error that looked like a broken server.

The client made it worse. A refusal ended the round, so the whole folder was read again before the next file went. Any change
in the folder also cut the wait short. On top of that the window made every row of its list again for each file, and did not
answer any more. While a file was sent, Windows kept other programs from writing in it, which can make a build fail.

## Decision

- Requests to `/dav`, `/dav-shares` and `/dav-sync` with an accepted app password have a count of their own per account,
  `Tidhold:RateLimiting:SyncPermitLimit`, 3000 per window by default. The browser keeps `PermitLimit`.
- An account's own limit also holds its synchronisation back when it is below `PermitLimit`. A higher one never slows the
  synchronisation down.
- Failed sign-ins stay counted by address, with the limit of a browser, and by the sign-in protection.
- A refused request with `Retry-After` is made again by the client after that time, up to one round interval, inside the same
  round. The window and the command line say until when. The file is closed meanwhile, and one that changed is left for the
  next round. The deletion of a folder is not made again after a wait: whether it is still empty has to be asked again. The
  first question when a folder is linked does not wait, because someone looks at the window.
- Someone who opens a page past the limit gets a page that explains the wait, in the language of the browser.
- The window reads the last changes at its own pace and only adds the new rows.
- A file opened to be sent lets other programs write in it, except those that want it for themselves alone. A file already
  open for writing is left for a later round. After the upload, the file must have the same length and date, and no program
  may have it open to write. Otherwise nothing is agreed on but the tag of the server, and the file is sent again. A file
  that becomes shorter on the way stops its own upload, not the round.
- A long body is announced first (`Expect: 100-continue`), so that a refusal does not cost its transfer.

## Alternatives Considered

### Raise the general limit
- **Pros**: one setting.
- **Cons**: it also covers people without an account, for whom the limit slows attacks down.
- **Why not**: the browser of the user would still share its count with the synchronisation.

### No limit for the synchronisation
- **Pros**: nothing to wait for.
- **Cons**: a stolen app password, or a client that loops, could take all the time of a small server.
- **Why not**: a high limit costs nothing in normal use.

### Several files in one request
- **Pros**: far fewer requests for tiny files.
- **Cons**: a new format, with its own errors for each file.
- **Why not**: the limit is no longer what slows the synchronisation down. It stays possible later.

## Consequences

### Positive
- A large synchronisation leaves the browser alone, and reaches its end without reading the folder again and again.

### Negative
- One app password can now send ten times more requests than before.
- A file written while it is sent may stand half written on the server until the next round replaces it. Large files, sent in
  parts, are published only when they did not change and no program has them open to write.
