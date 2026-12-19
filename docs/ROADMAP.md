# Roadmap

| Lot | Content | State |
|-----|---------|-------|
| T0 | Repository, quality harness (.NET and Svelte), ADRs 0001 to 0005, server skeleton with health checks and security headers, Svelte shell, E2E test | done |
| T1 | Forwarded headers from configured proxies, security log and fail2ban filter, rate limiting, startup diagnostics, every value a setting | done |
| T2a | SQLite with migrations and backup before migration | done |
| T2b | Accounts (ASP.NET Core Identity), setup code for the first administrator, cookie sessions, anti-forgery, progressive lockout per account and address | done |
| T2c | Second factors: authenticator app (TOTP), recovery codes, passkeys | done |
| T2d | Administration of users: invitation and password reset links, disable, administrator role, second factor reset, allowed networks | done |
| T2e | Groups, block list managed by the administrator | done |
| T2f | Svelte screens for sign-in, account, second factors and administration, with E2E tests | done |
| T3 | Storage locations, user homes, single authorization point, path value objects, streamed upload and download | done |
| T4 | File explorer in Svelte: browse, upload with progress, download, rename, move, delete | done |
| T5 | Shares between users and groups (read, write, manage), "shared with me" | done |
| T6 | Public links: random token, expiry, password, download limit, revocation, server-rendered pages | done |
| T7 | Thumbnails (libvips), PDF previews (LibreOffice on demand), mobile layout | done |
| T8 | Packaging: releases side by side, update and rollback commands, smoke checks | done |
| T9 | Move a user's data between storage locations from the interface | done |
| T10 | Security test suite against a test instance: OWASP ZAP, Nuclei, testssl.sh | done |
| T11 | Design pass on every screen: visual identity, colours, typography, icons, finish (ADR 0015) | done |
| Later | Chat (SignalR), WebDAV, online editing (WOPI) | |
