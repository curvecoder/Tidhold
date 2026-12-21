# ADR-0001: ASP.NET Core API with a compiled Svelte interface in one process

**Date**: 2026-12-18
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Tidhold replaces a Nextcloud installation used for family file sharing and ephemeral public links. Nextcloud needs PHP-FPM, a database server, Redis, cron and an office server. It is heavy in memory and hard to debug. Tidhold must run in a small LXC container on Proxmox, stay fast, and be open to other users and features (a chat among them). The file explorer, the main screen, needs drag and drop, multiple selection and parallel uploads with progress.

## Decision

We build one ASP.NET Core (.NET 10, Minimal APIs, OpenAPI) process that exposes the API and serves a Svelte 5 + TypeScript interface compiled to static files. Public share-link pages are rendered by the server. Node.js is a build tool only, never a production dependency.

## Alternatives Considered

### Razor Pages + htmx
- **Pros**: one language, simple debugging, very low memory.
- **Cons**: rich interactions need hand-written JavaScript outside any structure. No complete API by construction.
- **Why not**: the file explorer and the chat are the core screens, and they are the interactive kind.

### Blazor Server
- **Pros**: C# only.
- **Cons**: one SignalR circuit and server memory per connected user. Fragile on mobile networks. Unsuited to anonymous public links.
- **Why not**: contradicts the memory and mobile goals.

### Blazor WebAssembly
- **Pros**: C# only, client-side rendering.
- **Cons**: several megabytes to download before the first screen.
- **Why not**: slow first load on phones.

## Consequences

### Positive
- The interface uses the same API as future clients (mobile, WebDAV, scripts), which keeps it complete and tested.
- The server only runs the API and file transfers: the lowest memory footprint of the options.

### Negative
- Two languages and two toolchains (dotnet and npm). The quality harness covers both.

### Risks
- npm dependencies bring supply-chain risk: lock file, `npm ci`, `npm audit` in `verify.ps1`, few dependencies.
