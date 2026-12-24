# ADR 0056: ICU shipped with the release, and names composed once on update

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Tidhold composes every file and group name to one Unicode form (NFC), because macOS sends é as e followed by an accent
and Windows sends it as one character. Until 0.10 the server and tidholdctl ran in invariant globalization mode to save
memory. In that mode .NET returns non-ASCII text unchanged from `Normalize`, so a decomposed name was stored as sent: the
same name could exist twice, and a file written from a Mac could not be found from Windows. The tests ran with the system
ICU of Windows and did not see it. Aligning them with production showed three failures.

## Decision

The server and tidholdctl run with ICU and carry it in the release (`Microsoft.ICU.ICU4C.Runtime`, loaded with
`System.Globalization.AppLocalIcu`). At its first start, the server renames once the decomposed names of every home and
updates the shares, public links, versions, application passwords and trash entries that name them. A marker in the data
folder keeps later starts from walking the files again.

## Alternatives Considered

### Alternative 1: ICU from the system package
- **Pros**: smaller archive.
- **Cons**: the package name carries its version (`libicu72`, `libicu76`). An update by `tidholdctl update` does not run
  the installer, so a server updated that way would not start, and the new tidholdctl, which rolls back, would not start either.
- **Why not**: it breaks the update and rollback path for a saving in disk space only.

### Alternative 2: Normalization written in Tidhold
- **Pros**: invariant mode kept.
- **Cons**: the Unicode composition tables and rules to keep in step with each Unicode version.
- **Why not**: a large amount of delicate code for a need ICU already covers.

### Alternative 3: Refuse non-ASCII names that are not already composed
- **Pros**: no new dependency.
- **Cons**: every file with an accent sent from a Mac would be refused.
- **Why not**: unusable for the people Tidhold is for.

## Consequences

### Positive
- A name has one form whatever the device that sends it, on disk, in the database and in WebDAV.
- The server and tidholdctl start on a system without ICU, measured in a Debian container with its ICU files removed.

### Negative
- About 30 MB more in each program folder of the archive. Memory grows by about 2.4 MB at rest (259 MB against 257 MB in
  the same container, measured on 0.11 before release).
- The ICU version follows the NuGet package, not the system's security updates. ICU reads names and language tags, never
  network data.

### Risks
- Two names that differ only by their Unicode form, both present before the update, cannot both be composed. The server
  keeps the decomposed one as it is, logs a warning with its path, and the person renames one of them.
