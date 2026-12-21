# ADR-0030: Search by name, reading the disk at each search

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

Finding a file meant opening folders one by one, in the home and in every share. A family keeps tens of thousands of
files at most, on a small server whose memory matters more than its disk speed. The search covers names only; contents
are out of scope.

## Decision

`GET /api/files/search?q=` walks the user's home, then each folder shared with them, through the same access policy as
every file request, and returns the files and folders whose name holds the text, whatever its case. Links are not
followed. The walk stops after `Tidhold:Search:MaximumScannedEntries` entries or `MaximumResults` results and says so;
the text must be between `MinimumQueryLength` and `MaximumQueryLength` characters. The top bar holds the search field;
a result opens the folder that holds it.

## Alternatives Considered

### An index of names in the database
- **Pros**: instant answers on large homes.
- **Cons**: every change made outside Tidhold (WebDAV is in, but a copy straight to the disk is not) leaves the index
  wrong until a full rescan; more writes on every upload, move and delete.
- **Why not**: at a family's scale a walk takes well under a second, and it is always right.

### SQLite full-text search on names and contents
- **Pros**: finds words inside documents.
- **Cons**: text extraction for every format, a large index, and work on every change.
- **Why not**: out of scope for a light server; names answer most searches.

## Consequences

### Positive
- No state to keep in step with the disk, nothing to migrate.
- A share removed or a right withdrawn stops showing in the results at once.

### Negative
- A very large home answers more slowly, and past the scan limit some entries are not searched.

### Risks
- A search could keep the disk busy: the walk is bounded, stops when the client leaves, and the API's rate limit
  applies to it like any request.
