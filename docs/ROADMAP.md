# Roadmap

| Lot | Content | State |
|-----|---------|-------|
| T0 | Repository, quality harness (.NET and Svelte), ADRs 0001 to 0005, server skeleton with health checks and security headers, Svelte shell, E2E test | done |
| T1 | Forwarded headers from configured proxies, security log and fail2ban filter, rate limiting, startup diagnostics, every value a setting | done |
| T2 | Accounts (ASP.NET Core Identity, passkeys, TOTP), groups, administration of users, SQLite with migrations and backup before migration, progressive lockout per account and address, block list managed by the administrator | next |
| T3 | Storage locations, user homes, single authorization point, path value objects, streamed upload and download | |
| T4 | File explorer in Svelte: browse, upload with progress, download, rename, move, delete | |
| T5 | Shares between users and groups (read, write, manage), "shared with me" | |
| T6 | Public links: random token, expiry, password, download limit, revocation, server-rendered pages | |
| T7 | Thumbnails (libvips), PDF previews (LibreOffice on demand), mobile layout | |
| T8 | Packaging: releases side by side, update and rollback commands, smoke checks | |
| T9 | Move a user's data between storage locations from the interface | |
| T10 | Security test suite against a test instance: OWASP ZAP, Nuclei, testssl.sh | |
| Later | Chat (SignalR), WebDAV, online editing (WOPI) | |
