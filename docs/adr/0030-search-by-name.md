# ADR-0030: Search by name, reading the disk at each search

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

Finding a file meant opening folders one by one, in the home and in every share. A family keeps tens of thousands of
files at most, on a small server whose memory matters more than its disk speed. The search covers names only. Contents
are out of scope.

## Decision

`GET /api/files/search?q=` walks the user's home, then each folder shared with them, through the same access policy as
every file request, and returns the files and folders whose name holds the text, whatever its case and its accents: "ete"
finds "Été". Links are not
followed. The walk stops after `Tidhold:Search:MaximumScannedEntries` entries or `MaximumResults` results and says so.
The text must be between `MinimumQueryLength` and `MaximumQueryLength` characters. The top bar holds the search field.
A result opens the folder that holds it.

The walk has a thread of its own, so that a long one does not hold the threads that answer the other requests, and a user
runs `MaximumConcurrentPerUser` searches at most at once. The limit
of entries went from 200,000 to 1,000,000 on 2026-12-27, after a first home of 450,000 files. Reading the names of 250,000
files took 2 to 4 seconds on the development computer.

## Alternatives Considered

### An index of names in the database
- **Pros**: instant answers on large homes.
- **Cons**: every change made outside Tidhold (WebDAV is in, but a copy straight to the disk is not) leaves the index
  wrong until a full rescan. More writes on every upload, move and delete.
- **Why not**: at a family's scale a walk takes well under a second, and it is always right.

### SQLite full-text search on names and contents
- **Pros**: finds words inside documents.
- **Cons**: text extraction for every format, a large index, and work on every change.
- **Why not**: out of scope for a light server. Names answer most searches.

## Consequences

### Positive
- No state to keep in step with the disk, nothing to migrate.
- A share removed or a right withdrawn stops showing in the results at once.

### Negative
- A very large home answers more slowly, and past the scan limit some entries are not searched.

### Risks
- A search could keep the disk busy: the walk is bounded, stops when the client leaves, and the API's rate limit
  applies to it like any request.
