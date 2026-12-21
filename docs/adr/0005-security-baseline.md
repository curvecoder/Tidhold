# ADR-0005: Security baseline for an Internet-facing instance

**Date**: 2026-12-18
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

Tidhold is exposed on the Internet through the owner's domain and Nginx Proxy Manager, and may host other people's data. Security and performance are the first two priorities.

## Decision

- Forwarded headers are accepted only from configured proxies, so rate limiting, bans and audit see the real client address.
- A dedicated security log in a stable, documented format (failed sign-in, failed second factor, invalid link token, denied access) with ready-made fail2ban filter and jail. CrowdSec can read the same log.
- In-process protection that works without fail2ban: rate limits per address (lot T1) and per account, progressive lockout, block list managed by the administrator, optional address restriction for administration (lot T2, since they need accounts and the database).
- Every limit, duration and header is a setting with a safe default, validated at start (charter Rule 18).
- ASP.NET Core Identity with passkeys and TOTP. Second factor mandatory for administrators. Identical error messages whether an account exists or not. Revocable sessions.
- Strict HTTP: CSP without external origins, HSTS, anti-forgery, secure cookies. Uploaded files are always served as downloads.
- Public links: at least 128 random bits, mandatory expiry, optional password and download limit, immediate revocation.
- Scripted security tests: authorization integration tests in `verify.ps1`, dependency audit (`dotnet list package --vulnerable`, `npm audit`), and against a test instance OWASP ZAP, Nuclei and testssl.sh before releases.

## Alternatives Considered

### Rely on the reverse proxy only
- **Pros**: less application code.
- **Cons**: the proxy cannot see failed sign-ins or invalid tokens.
- **Why not**: the application knows which requests are attacks.

### VPN-only access
- **Pros**: nothing exposed.
- **Cons**: public links stop working for people outside the VPN.
- **Why not**: public links are a core use.

## Consequences

### Positive
- Protection does not depend on one layer. Tests make it verifiable.

### Negative
- More code and tests in the core before the first feature.

### Risks
- A missing forwarded-header configuration makes every client share one address: the diagnostics page checks it.
