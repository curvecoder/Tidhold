# ADR 0049: vCard 4.0 stored as sent, and the import of calendar and contacts files

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T45 completes calendars and contacts (ADR 0045) on two points.

The address books advertised vCard 3.0 only and read no version at all. Recent clients and exports write vCard 4.0
(RFC 6350), and RFC 6352 lets a client ask, in a report, for the cards in one version. Converting between versions
means rewriting properties whose shape changed (photos, types, addresses), which is the kind of large code ADR 0045
chose not to carry.

People who come from Google or Nextcloud hold their agenda and contacts as exported files: one `.ics` for a calendar,
one `.vcf` for an address book. Setting up a device that holds the old data is not always possible, so the interface
must take these files. A file holds thousands of objects, and the server runs on a small machine.

## Decision

**vCard 3.0 and 4.0, never converted.** An address book advertises `text/vcard` in versions 3.0 and 4.0 in
`supported-address-data`. A card must hold exactly one `VERSION`, 3.0 or 4.0. Another version, such as 2.1, is refused
with `supported-address-data`. A 4.0 card must have a formatted name (`FN`), as RFC 6350 requires. The `UID` stays
optional in both versions, as before. Cards are stored and served as sent. A `GET` and a report that names no version
return each card in its own version. A report whose `address-data` asks for version 3.0 or 4.0 gets the cards of that
version, and each other card is answered `415` with `supported-address-data-conversion`, as RFC 6352 5.1.1 asks when a
server does not convert: the client still gets every card it can read. A report asking for another media type or
version is refused whole with `403` and `supported-address-data`.

**One route for the import.** `POST /api/collections/{id}/import` takes the file as its body, with the session cookie
and the anti-forgery token only, like the other writes of the interface. The caller must own the collection or hold a
share with the write right. A collection they cannot open answers `404`, a read-only share `403`. Two settings bound
the work: `MaximumImportBytes` (10 MiB) and `MaximumImportObjects` (10 000). The body limit of the route is the first
plus one byte, so that a longer body, even one sent without a length, is answered with the import's own `413` and
message rather than cut by the server.

**Split while reading.** The body is read line by line through a strict UTF-8 decoder. A file in another encoding is
refused whole with `400`. Lines are unfolded only to find the component boundaries. The text kept for each object is the
physical lines as written, so folded lines are stored folded. A `.vcf` is cut into its cards. An `.ics` is cut into one
calendar object per `UID`: a repeating event and the occurrences it overrides stay together wherever they stand in the
file, and each object receives a copy of the `VTIMEZONE` components its times name. Of the calendar's own properties,
only `VERSION`, `PRODID` and `CALSCALE` are kept: `METHOD` must not be stored (RFC 4791 4.1), and `X-WR-CALNAME` names
the exported calendar, not an event. Reading stops as soon as the file holds more objects than the limit, and nothing is
stored. The objects are held in memory until they are written. The file limit alone does not bound them: ten thousand
events that name one long time zone each receive a copy of it. Their sizes are added up before any text is built. An
object over `MaximumObjectBytes` is refused as `too-large`, and a file whose objects would take more than
`MaximumImportTextBytes` (32 MiB) together is refused whole with `413`. Grouping by `UID` needs
the whole file in any case, since an override may come after other events.

**The same checks as a device.** Each object goes through the parser of a `PUT`, with `MaximumObjectBytes` on its size.
A refused object does not stop the others. The report lists the first 20 refusals with the object's name and a reason
(`not-valid`, `unsupported-component`, `unsupported-version`, `too-large`, `duplicate-uid`), and counts them all.

**Same `UID`, same object.** An object whose `UID` the collection already holds replaces it under its existing name,
and is counted as replaced. When the stored text is the same, nothing is written, the object takes no revision and is
counted as unchanged: devices have nothing to fetch. Only an object of the same size is read back to compare. A new
object takes a random name. Importing the same calendar twice adds nothing twice.

**A `UID` derived from the content for cards without one (T46).** Google Contacts exports cards without `UID`, and a
`PUT` gives such a card its resource name as `UID`, so each import of the same file added every card again. At import,
a card without `UID` now receives `urn:tidhold:import:` followed by the SHA-256, in hexadecimal, of its unfolded lines
without `REV` and `PRODID`, which an export rewrites each time. The line is written into the stored card before its end
line, so the card keeps that `UID` in every later import and on every device. Different cards get different `UID`s.
The same card twice in one file is imported once instead of being refused as `duplicate-uid`. A card edited between two
imports gets another `UID` and is added beside the old one: without an identifier in the file, nothing tells an edit
from another contact. Events without `UID` stay refused as `not-valid`: RFC 5545 requires it, a device's `PUT` refuses
them, and the exports tried always carry one.

**One transaction, one revision per object.** The writes run in one transaction that first raises the revision of the
collection, as a `PUT` does, so devices writing at the same moment wait for it. Each object takes its own revision, and
the collection ends at the last one. One revision shared by all objects would break `sync-collection`: an answer cut
after `MaximumSyncResults` changes gives a token at the revision of its last change, and the rest of the objects at that
same revision would never be sent. Devices see the new collection tag and fetch the objects at their next sync.

**Limits stop the import cleanly.** Before each object, the import checks the collection's limit of objects and the
storage left to its owner, through the same reservation as uploads. The first object that does not fit stops the
import. The objects before it are committed, the object itself and the rest are not written at all, and the report
says why it stopped and how many were left out.

## Alternatives Considered

### Converting cards between vCard 3.0 and 4.0

- **Pros**: a client asking for one version would get every card.
- **Cons**: properties change shape between the versions (`PHOTO` as data or as a URI, `TYPE` values, `ADR` labels),
  and a lossy conversion would rewrite what clients stored.
- **Why not**: the clients aimed at accept both versions and do not ask for one. RFC 6352 provides the `415` answer for
  servers that do not convert.

### All imported objects at one revision

- **Pros**: one change of the collection, the simplest code.
- **Cons**: the cut of a sync answer leans on revisions that grow by one for each change.
- **Why not**: a large import would lose objects for the devices that sync changes.

### Importing all or nothing

- **Pros**: no half-imported file.
- **Cons**: one card in vCard 2.1, or a storage short by a few kilobytes, would refuse thousands of good objects.
- **Why not**: the report tells exactly what was left out, and importing the file again replaces what is already there.

### Uploading the file to the home and importing from there

- **Pros**: reuses the upload of files and its progress.
- **Cons**: the file would count twice in the storage, and a file of the home would have to be cleaned up.
- **Why not**: calendar files are small. A body of 10 MiB at most needs no resumable upload.

### Matching cards without `UID` by their name

- **Pros**: an edited card would replace its old version.
- **Cons**: two contacts with the same name would become one, and the first would be lost.
- **Why not**: a duplicate the owner deletes costs less than a contact lost without notice.

## Consequences

### Positive

- Address books take the cards of recent clients and exports, and serve them unchanged.
- A Google or Nextcloud export becomes a calendar or an address book in a few clicks, with the same limits and checks
  as a device.

### Negative

- A client asking for vCard 4.0 does not receive the cards stored in 3.0, and the other way round.
- A card without a `UID` that was edited between two imports is added again beside the old version.
- An import holds up to the whole file in memory, a few times its size as text, for the time it runs.

### Risks

- Calendar exports of other services than Google and Nextcloud were not tried. A file that relies on a calendar-wide
  property, such as a time zone named only in `X-WR-TIMEZONE`, keeps its floating times as written.
