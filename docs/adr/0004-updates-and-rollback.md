# ADR-0004: Releases side by side, health checks and rollback

**Date**: 2026-12-18
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Updating Nextcloud and diagnosing a failed update is long and uncertain. Tidhold must update in one step, detect problems by itself, and roll back easily.

## Decision

- A release is a self-contained archive with checksums. On the server: `releases/<version>/`, a `current` link to the active one, and `data/` outside every release.
- An update downloads and verifies the archive, backs up the database, switches `current` and restarts. It then waits for `/health/ready` and runs smoke checks; on failure it switches back automatically.
- Startup validates configuration and environment (data folder writable, free space, schema version, external tools) and refuses to start with a message that names the problem.
- Database migrations follow expand then contract, so version N-1 runs on the schema of version N; a backup is taken before each migration.
- `/health/live` and `/health/ready` are public, contain no secret, and can be used by monitoring tools.

## Alternatives Considered

### In-place file replacement
- **Pros**: simplest.
- **Cons**: no previous version to return to.
- **Why not**: rollback is a requirement.

### Docker images only
- **Pros**: familiar rollback by tag.
- **Cons**: adds a container runtime to a small LXC.
- **Why not**: a single-container image remains possible later, as a packaging, not as the only path.

## Consequences

### Positive
- Rollback is one link switch, usually without restoring the database.

### Negative
- Migrations need discipline (two-step removals).

### Risks
- A migration that cannot be expanded/contracted: the pre-migration backup is the fallback, and the release notes say so.
