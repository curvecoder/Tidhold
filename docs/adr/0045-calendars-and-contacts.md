# ADR 0045: Calendars and contacts over CalDAV and CardDAV, in the database

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T40 gives each account its calendars and address books, kept on its own server and read by the apps people already
use: DAVx5 on Android, the Calendar and Contacts apps of iPhone, iPad and Mac, and Thunderbird. A family also shares
calendars and address books: the children's activities, the household's contacts.

These clients speak CalDAV (RFC 4791) and CardDAV (RFC 6352), both built on WebDAV, which Tidhold already serves for
files with app passwords (ADR 0027, 0029, 0044). They need much less than the full standards: discovery, listing,
reading and writing single events and cards, a few reports, and a way to fetch only what changed. Tidhold runs as one
process with little memory on a small machine, so the design keeps to that subset and adds no dependency.

## Decision

**A module of its own.** `Tidhold.Server.Calendars` is an optional module (ADR 0002), switched on by
`Tidhold:Calendars:Enabled` and mapped only when WebDAV is switched on too, since it signs in with app passwords. Its
tables stay when it is switched off.

**Storage in SQLite.** An event, a task or a card is one row of `PimObjects` holding the text the client sent, as it
sent it, and the few fields the server needs to answer: its resource name, its `UID`, its component (`VEVENT`, `VTODO`
or `VCARD`), and for calendars the start and end of the time it may cover. A collection (`PimCollections`) is a
calendar or an address book of one account, with a name and a color. Objects are small and many, so rows in the
database cost far less than files on disk, are backed up with it, and need no path checks. Each row keeps the size of
its text, and the sizes count in the storage quota of the collection's owner, whoever writes them: without that, 50
collections of 10 000 objects would let one account fill the disk. A `PUT` past the quota is refused with `507` and
`DAV:quota-not-exceeded` (RFC 4331). Limits per account and per collection, and on the size of each object and each
request, are settings, with defaults sized for a family (10 000 objects of 256 KiB at most per collection).

**Addresses.** `/dav-principal/` is the principal of the signed-in account, the same address for every account, so
that no address tells a user name. `/dav-calendars/` and `/dav-contacts/` are the calendar home and the address book
home. Each collection is `/<home>/<id>/`, with a random id that cannot be guessed, and each object is
`/<home>/<id>/<name>`, with the name the client chose. `/.well-known/caldav` and `/.well-known/carddav` (RFC 6764)
answer `301` to the principal for any method. A home lists the account's own collections and the ones shared with it.
When an account has no calendar, or no address book, its first use creates one, named in the account's language. A
filtered unique index keeps that to one even when two requests arrive at once.

**The subset served.** `OPTIONS` (`DAV: 1, 3, calendar-access, addressbook`), `PROPFIND` with depth 0 and 1 on the
principal, the homes, the collections and the objects, with the properties clients ask for (`current-user-principal`,
`calendar-home-set`, `addressbook-home-set`, `current-user-privilege-set`, `supported-calendar-component-set`,
`supported-report-set`, `getctag`, `sync-token`, `getetag`, `calendar-color` and the usual DAV ones). Unknown
properties are answered `404` in their own `propstat`, as RFC 4918 asks. `GET`, `HEAD`, `PUT` and `DELETE` on objects.
`PROPPATCH` on a collection stores its name and color for its owner. Other properties clients set, such as an order or a time zone, are answered `200` without being stored, since some clients stop syncing a collection whose `PROPPATCH` fails, and the next `PROPFIND` shows they were not kept. `REPORT` serves `calendar-multiget`,
`addressbook-multiget`, `calendar-query`, `addressbook-query` and `sync-collection` (RFC 6578). Collections are created,
renamed and deleted in the interface, so `MKCALENDAR`, extended `MKCOL` and `DELETE` of a collection answer `403`, and
`MOVE`, `COPY`, `LOCK` and `UNLOCK` answer `405`.

**Checks on what is stored.** A `PUT` reads the body up to `MaximumObjectBytes`, refuses text that is not UTF-8, and
parses it: one `VCALENDAR` holding events or tasks of one kind and one `UID`, or one `VCARD`. Lines are unfolded and read
in one pass, with a fixed bound on the nesting of components. A time outside the years 2 to 9998, or a duration that
would end past them, is refused with `valid-calendar-data`, so that the bounds the server computes never leave the range
of `DateTime`. A `UID` already used by another object of the collection
is refused with `no-uid-conflict`. Precondition headers are read by the same `WritePreconditions` as files (ADR 0044):
`If-None-Match: *` refuses to replace an object, a stale `If-Match` answers `412`. The check and the write run inside one
database transaction, after the collection's revision is raised, so that two clients cannot both win.

**Entity tags and changes.** Each collection holds a revision number, raised by every change of one of its objects. The
object keeps the revision of its last change, which is also its entity tag, strong since the stored text changes with
it. A deleted object leaves a row in `PimRemovals` with its revision. `sync-collection` answers the objects changed and
the names removed since the revision its token names, and the new token. Removals older than `ChangeRetentionDays`
are dropped when the next removal is written. A token older than the oldest one kept, or of another collection, is
refused with `valid-sync-token`, and the client then reads the whole collection again, which every client does on its own.
One answer holds at most `MaximumSyncResults` changes, or the `DAV:limit` of the client when it is lower. A longer list
is cut, the answer then holds a `507` for the collection itself, and its token names the last change answered, from
which the client asks for the rest (RFC 6578 3.6). Only names and revisions are read for the page. The objects are then
read by batches of `ObjectsPerRead`, with their text only when the client asked for `calendar-data` or `address-data`.
Multigets are read by the same batches, so that a report never holds more than one batch of objects in memory.

**XML bodies.** Bodies are read with DTDs prohibited and no resolver, up to `MaximumRequestBytes`. A first pass with
the reader alone refuses with `400` any body nested deeper than 32 elements: LINQ to XML reads the text of an element
recursively, and a body nested a hundred thousand times would overflow the stack of the process, which no handler can
catch.

**Time ranges without expanding recurrences.** `calendar-query` filters on the component and on a `time-range`. The
server stores, for each object, the earliest start and the latest end of its components. A time with a `TZID` or no zone
at all, and a date without a time, are read as UTC and widened by 14 hours each way, the largest offset of a time zone,
so that no event is missed whatever its zone. An event that repeats (`RRULE` or `RDATE`) has no end: it is returned for
every range after its start. A task with neither start nor due date matches every range. The server therefore returns
at most a few events too many, never one too few, and clients that ask for a range show only the occurrences inside it
from the data they receive. Recurrences are never expanded on the server, and `expand` or `limit-recurrence-set` in a
request are ignored: the full object is always returned. Other filters of `calendar-query` are ignored for the same
reason. `addressbook-query` reads `prop-filter` with `text-match` (`equals`, `contains`, `starts-with`, `ends-with`,
case-insensitive, with `negate-condition`) and `is-not-defined`, combined with `anyof` or `allof`.

**Sharing as for folders.** A collection is shared with an account or a group, for reading or for reading and writing,
in `PimGrants`, whose rows have the shape of the grants of a folder (ADR 0009): one user or one group, a check
constraint, and the rights `read` and `write`. Managing a share stays with the owner. The access of a user is decided
from database ids alone: the owner, else the highest right among their own grant and their groups' grants, and the
owner must not be disabled. A collection that a user cannot open answers `404`, the same as one that does not exist, so
nothing tells another account's collections apart from missing ones. A reader gets `403` on `PUT`, `DELETE` and
`PROPPATCH`, and `current-user-privilege-set` tells clients in advance, so they show the calendar as read-only.

**App passwords with a scope.** `AppPassword.Scope` is `files` or `calendars` (migration `CalendarsAndContacts`,
existing passwords are `files`). A password for files opens `/dav/` and `/dav-shares/` as before. A password for calendars
and contacts opens the principal and the two homes, and nothing else. A password limited to one folder (ADR 0044) is
always a files password. Each side answers `403` to a password of the other scope. A device that needs both, such as a
phone that also syncs photos, holds two passwords, and losing one gives away only what it opens.

**The interface.** The account page has a **Calendars and contacts** section: the addresses to give the apps, the
account's calendars and address books with their address, a form to create one, renaming, deletion with a confirmation,
and sharing with the same directory search as folders. The collections shared with the account are listed with their
owner and right. These routes are under `/api/collections` and take the session cookie only.

**Security.** XML bodies are read into memory up to `MaximumRequestBytes`, then parsed with DTD processing prohibited,
no resolver and a cap on the characters of the document, so no entity is ever expanded or fetched. Object names are
checked (no `/`, `\`, control characters, `.` or `..`, at most 255 characters) and only ever used as keys of database
rows, never as paths. Every route looks up the collection through the access reader before it reads an object, and every
object query filters on the collection id. The requests count against the account in the rate limiter, and failed app
passwords count against the address, as for WebDAV.

## Alternatives Considered

### Expanding recurrences on the server

- **Pros**: `calendar-query` would return exactly the events of the range.
- **Cons**: a full RRULE engine with time zones, `EXDATE`, `RECURRENCE-ID` overrides and the `VTIMEZONE` of each object,
  which is a large and subtle piece of code, or a dependency.
- **Why not**: the clients this lot aims at sync whole collections with `sync-collection` or a listing, and expand
  recurrences themselves. A query returning a repeating event for a range it may not touch is harmless to them.

### Objects as files in the home

- **Pros**: one storage for everything, and backups of the files hold the calendars.
- **Cons**: thousands of tiny files, a revision and an index that the file system does not give, and names chosen by
  clients written as paths.
- **Why not**: rows in SQLite give the revision, the `UID` index and the time range in one place, with no path to check.

### A library such as a CalDAV server or an iCalendar parser

- **Pros**: more of the standards covered.
- **Cons**: the maintained .NET libraries either bring their own web framework and storage, or parse the whole object
  model with recurrence expansion. Either is a new supply chain for features this lot does not use.
- **Why not**: the server needs four fields of each object, which a line reader of a hundred lines gives.

### One password for files, calendars and contacts

- **Pros**: one step less for a device that needs both.
- **Cons**: a calendar app would hold a key to every file.
- **Why not**: two passwords cost one step and keep each device to what it uses.

## Consequences

### Positive

- DAVx5, Apple devices and Thunderbird can find, read and write calendars and contacts with the server address, the
  user name and an app password.
- A calendar or an address book is shared like a folder, read-only or read-write, with an account or a group.
- The data lives in the database, with its backups, and costs no file handles.

### Negative

- A time-range query may return repeating events outside the range. Clients that rely on the server to expand
  recurrences, which none of those aimed at does, would show them on their first date only.
- Scheduling (invitations sent by the server, `schedule-inbox`), free-busy reports, the sharing extensions of Apple and
  of CalendarServer, and creating collections from a client are not served. Invitations still work when the client
  sends them by e-mail itself, as Thunderbird does.
- Calendar data counts in the storage quota, so a full quota stops the sync of new events as well as uploads.

### Notes of 2026-12-27

- The first reading of a long collection is cut into pages. Its token carries the revision that reading began at
  (`<revision>-<start>`), so that the rest can be read after removals were forgotten or the collection was restored.

### Risks

- The subset was checked against the requests these clients are known to send, replayed in integration tests. No real
  client ran against the server while this lot was written, so a client version that asks for something else may need
  a fix.
- The `UID` of a card is optional in vCard 3.0. A card without one takes its resource name as `UID`, which clients do
  not see.
