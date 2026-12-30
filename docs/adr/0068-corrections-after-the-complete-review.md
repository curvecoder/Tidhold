# ADR-0068: Corrections after the first complete blind review

**Date**: 2026-12-28
**Status**: accepted. Completes ADR 0012, 0028, 0037, 0039, 0050, 0059 and 0061
**Deciders**: project maintainer

## Context

Six reviewers who did not know the project read all of it before version 0.15.0. Most of their findings are plain defects,
corrected with a test. A few corrections change a rule another record had set. They are gathered here.

## Decision

- **A replaced file never leaves its name** (ADR 0028). Its old content becomes a version through a hard link, then the new
  content takes the name in one rename. A crash between the two leaves the old file in place. A disk without hard links still
  moves the old file away first.
- **A database restore is one rename** (ADR 0012). It is written beside the database, then takes its place. The switch to
  another release and a restore of a backup (ADR 0050) go on to their end once begun, whatever the terminal does.
- **A damaged file of a backup is copied again** (ADR 0050) rather than shared once more by the next copy.
- **The probe of `tidholdctl` may come from the server's own address** (ADR 0039), so that an update works when the server
  listens on the local network and the signed-in area is restricted.
- **What gives a way in asks for the password again** (ADR 0037): the administrator role, the reset of second factors, and the
  link to choose a new password. Since 2026-12-30, deleting an account and deleting its kept files ask for it too: a stolen
  session must not be enough to remove someone's files.
- **A rename made on the server is followed as a rename** (ADR 0059). A folder is recognised by all it held, a file by its
  name and its tag. What is not certain stays a deletion and a download, which the limit on deletions covers.
- **Two files are compared by their digests before a download** (ADR 0059). `GET /dav-sync/digests` gives the SHA-256 of each
  block. An older server does not know the route, and the client downloads as before.
- **A whole disk may be synchronised** (ADR 0061), except the one of the system. The folders a system keeps on a disk are
  always left out.

## Alternatives Considered

### A digest in every listing
- **Pros**: identical files are recognised without another request.
- **Cons**: the server would read every file of the account for each listing, or keep digests up to date for files changed
  outside Tidhold.
- **Why not**: the comparison is needed once per file, on the first synchronisation.

### Reading every file to find changes that keep the size and the date
- **Pros**: no change goes unseen.
- **Cons**: hours of reading for a disk of films, at each full listing.
- **Why not**: Unison and rsync make the same choice. The guide names the case.

## Consequences

### Positive
- Two disks that already hold the same files are linked without moving their content.
- A cut of the terminal or of the power leaves a server that starts.

### Negative
- The server reads the whole of a file that is compared. Comparisons are counted per account, as listings are.
- A client away for longer than the journal is kept still sees a file changed on the server as a conflict, and keeps both.

- After a crash of the server, a power cut during the restore of the database, between two renames, leaves the old database
  without its last changes. They are in the file `tidhold.db-wal.replaced-<time>` beside it.
- An administrator's session still creates an ordinary account or a service account without the password. Neither can get
  administrator rights without it.
- A rename on the server that only changes the case of a name is not followed as a rename on Windows, where both names are the
  same place: the old one goes to the trash of the computer, and the new one is downloaded by the next round.

### Risks
- A file moved on the server and replaced within the same instant by another of the same name, size and date would be taken
  for the first one. The date is precise to a ten-millionth of a second.
