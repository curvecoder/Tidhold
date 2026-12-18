# ADR-0002: Modular monolith with compiled modules

**Date**: 2026-12-18
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Tidhold starts with files, sharing and public links, and must accept later features (chat first) without making updates fragile. Nextcloud's runtime apps are a frequent cause of broken upgrades and an entry point for unreviewed code.

## Decision

Tidhold is one process made of a core (users, groups, permissions, storage, audit, notifications, real-time hub, settings, health) and one module per feature (files, sharing, public links, chat…). Modules own their endpoints, services, tables, screens and tests, talk to each other only through the core, and are compiled and released with the application. An administrator can switch a module off: it then exposes no route.

## Alternatives Considered

### Runtime plugins (assemblies loaded at start)
- **Pros**: third parties can extend the product.
- **Cons**: version drift on updates, unreviewed code in the process, harder rollback.
- **Why not**: security and simple updates come first.

### Microservices
- **Pros**: independent deployment.
- **Cons**: several processes, network calls, more memory and operations.
- **Why not**: contradicts the single-process, low-memory goal.

## Consequences

### Positive
- One version, one test run, one rollback for the whole product.
- A disabled module has no attack surface and no cost.

### Negative
- Adding a feature means a new release of the application.

### Risks
- Modules drifting into each other: architecture tests enforce the boundaries.
