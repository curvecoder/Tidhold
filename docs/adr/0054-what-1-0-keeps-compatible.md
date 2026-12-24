# ADR 0054: What version 1.0 keeps compatible, and the tests that hold it

**Date**: 2026-12-24
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T50 prepares version 1.0. From then on, people update a server they already run with `tidholdctl update`, and roll
back with `tidholdctl rollback` when the new version fails. An update must not break what the server already holds or
what its users built on it: the database, the settings file the administrator wrote, the backups on another disk, and
the scripts and tools that call the API with a token. Before 1.0 only the API had a guard (ADR 0041). Its document also
described only the success answers, which Schemathesis reported (ADR 0053).

## Decision

From 1.0, four things stay compatible within version 1, each held by a test that fails the build:

- **The API under `/api/v1`**: routes and fields are added, never removed or changed. `docs/api/openapi-v1.json` is the
  published copy, and `StableApiDocumentTests` compares the served document with it (ADR 0041).
- **The database**: a migration, once recorded, never changes and is never removed. `compatibility/migrations.txt` lists
  each migration with a SHA-256 of its code and its designer file, and `CompatibilityRulesTests` fails when one differs,
  disappears, or is not recorded. A change to the schema is always a new migration.
- **The settings**: a setting keeps its name. `compatibility/settings.txt` lists every setting of the server and of
  tidholdctl, and `CompatibilityRulesTests` fails when one is no longer read or is not recorded.
- **Backups**: `manifest.json` carries a format number (ADR 0050). A new layout raises it, and tidholdctl keeps reading
  the older ones.

The API documents now describe the problems each route can answer (400, 401, 403, 404, 413, 429) with one
`ProblemDetails` schema, in the RFC 9457 shape the server already sends.

## Alternatives Considered

### A test that upgrades a real 1.0 database
- **Pros**: proves the upgrade end to end.
- **Cons**: needs a database file of each release kept in the repository, and only covers what that file holds.
- **Why not**: the migrations are what upgrades a database, so keeping them unchanged covers every release at once. The
  server already applies all migrations to a new database in its tests.

### Freezing by review only
- **Pros**: no list to keep up to date.
- **Cons**: a renamed setting or a regenerated migration looks harmless in a diff.
- **Why not**: these are the mistakes a reviewer misses. The lists make them fail the build.

## Consequences

### Positive
- An update cannot lose the administrator's settings, break the history of migrations, or break a client of `/api/v1`
  without a failing test first.
- API clients know the shape of the errors they get.

### Negative
- Each new migration and setting adds a line to a list. The failing test prints the line to add.

### Risks
- A setting whose meaning changes while its name stays is not caught. Its description in `docs/configuration.md` says
  what it does, and a change of meaning is a new setting.
