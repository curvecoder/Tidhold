# ADR-0003: SQLite for metadata, files on disk behind storage locations

**Date**: 2026-12-18
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Files can be large and must never be loaded in memory. Users are isolated, share folders with other users, and an administrator must be able to move a user's data to another disk from the interface. A separate database server would cost 200 to 400 MB of memory.

## Decision

- Metadata (users, shares, links, audit) lives in SQLite (WAL mode), inside the process. PostgreSQL stays an option for larger installations.
- File content stays on disk. The database never stores an absolute path: it stores a storage location (declared by the administrator) and a path relative to it. A user's home is a location plus a relative folder.
- Every file access goes through a single authorization point. Paths are value objects that refuse to leave their root.
- Moving a user between locations is a tracked background job: checks, read-only mode, copy with hash verification (or rename on the same disk), switch, old copy kept for a delay, resumable after an interruption.

## Alternatives Considered

### PostgreSQL or MariaDB by default
- **Pros**: concurrent writes at large scale.
- **Cons**: a second service, memory, administration.
- **Why not**: SQLite covers the expected load. PostgreSQL stays possible.

### Absolute paths in the database
- **Pros**: simpler at first.
- **Cons**: moving data rewrites every row of shares, links and thumbnails.
- **Why not**: relocation from the interface is a requirement.

## Consequences

### Positive
- Relocation changes one row. Shares and links keep working.
- Transfers cost the same memory whatever the file size.

### Negative
- Writes are serialized by SQLite (acceptable up to hundreds of writes per second).

### Risks
- A location on removable or network storage disappears: locations have a health state and are marked unavailable instead of failing silently.
