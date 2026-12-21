# ADR-0007: Interface routing in the URL fragment, one API client

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

The account screens (lot T2f) are the first screens of the Svelte interface beyond the readiness check. They need routes
(sign-in, account, administration, invitation and reset links) and a shared way to call the API with the session cookie and
the anti-forgery header. Invitation and reset links carry a secret token that an administrator sends to a person.

## Decision

- Routes live in the URL fragment (`#/account`, `#/link/<token>`), read by a small parser (`web/src/lib/router.ts`). No router
  library.
- Every call goes through one `ApiClient` (`web/src/lib/api.ts`): it adds the anti-forgery header to every request that is not
  a GET, reads the state again after each sign-in and sign-out (the token belongs to the signed-in user), and turns problem
  details into an `ApiError` whose message the screens show.
- Screens keep the logic they cannot hold in TypeScript modules to a minimum. The modules are tested by Vitest, the screens by
  Playwright against the real server.
- The E2E server runs in HTTPS with the .NET development certificate.

## Alternatives Considered

### Path routes (`/link/<token>`) with the server's fallback to `index.html`
- **Pros**: cleaner addresses.
- **Cons**: the token would reach the server and proxy access logs, and the `Referer` of any request the page makes.
- **Why not**: a link token is a credential until it is used. The fragment never leaves the browser.

### A router library (svelte-spa-router, SvelteKit)
- **Pros**: nested routes, guards.
- **Cons**: a dependency or a second build model for six routes.
- **Why not**: the parser is 30 lines and tested.

### E2E over plain HTTP
- **Pros**: no certificate needed.
- **Cons**: the server sets its cookies `Secure` and its anti-forgery check refuses plain HTTP, and the browser offers WebAuthn
  only on pages without certificate error.
- **Why not**: weakening the server for its tests would test another server.

## Consequences

### Positive
- Link tokens stay out of every log. The server's fallback to `index.html` serves every route.
- One place decides how the interface talks to the API.

### Negative
- Addresses carry a `#`.
- The E2E tests need a trusted development certificate (`dotnet dev-certs https --trust`, once per machine). `verify.ps1`
  checks it and names the command when it is missing.
