# Progress

## 2026-12-18: lot T0 done

- Solution `Tidhold.slnx` (.NET 10): `src/Tidhold.Server`, `tests/Tidhold.Server.Tests`, `tests/Tidhold.Architecture.Tests`, `tests/Tidhold.Tests.E2E`. Tests run on Microsoft.Testing.Platform (`global.json`), xunit v3, coverage with `coverlet.MTP`.
- Build outputs, test results and coverage go to `<ARTIFACTS_ROOT>/Tidhold` (default `D:\Claude\Temp\Tidhold`).
- Server: `Tidhold:Storage:DataDirectory` validated at startup, `/health/live` (no check) and `/health/ready` (data directory writable), security headers with a strict CSP, static interface with fallback to `index.html`.
- Interface: Svelte 5 + TypeScript in `web/`, built into `src/Tidhold.Server/wwwroot` (ignored by Git); shows the server readiness.
- `verify.ps1`: npm ci, dotnet format, svelte-check, npm audit, interface build, Release build with warnings as errors, vulnerable NuGet packages, Vitest, xUnit and Playwright tests, SonarQube. Last run: Quality Gate PASSED, coverage 98 %.

## 2026-12-19: lot T1 done

- Every value is a setting (charter Rule 18): settings classes with `SectionName`, defaults in `appsettings.json`, reference in `docs/configuration.md` / `.fr.md`. `ConfigurationRulesTests` fails on a setting missing from either, on a documented setting the server no longer reads, and on a `TimeSpan.From*` or URL literal outside settings classes (checked by injecting one).
- Forwarded headers trusted only from `Tidhold:ReverseProxy:KnownProxies` / `KnownNetworks`, validated at start; ignored while both are empty.
- Rate limiting per client address (fixed window, 300 per minute by default, `/health` exempt), `429` with `Retry-After`.
- Security log `logs/security.log` under the data folder, one line per event, path percent-encoded so no field or line can be forged. fail2ban filter and jail in `deploy/fail2ban/`, tested against the lines the server writes; `docs/operations/fail2ban.md` explains why fail2ban runs on the proxy machine.
- Start creates the data folder or stops with a message naming it; `/health/ready` reports `Degraded` below `Tidhold:Storage:MinimumFreeSpaceMegabytes`.
- Errors in problem+json with `traceId`; unknown `/api/*` routes answer 404 instead of `index.html`.
- Security headers and HSTS configurable.

### Security review of T1 (fixed the same day)

- Flaw found while testing: with `KnownProxies` and `KnownNetworks` both empty, ASP.NET Core's forwarded headers step trusts every sender, so any client could choose its address. Tidhold now applies no forwarded header until a proxy is declared, and warns once when an undeclared address sends `X-Forwarded-For`.
- Security log: one event per client and interval, bounded queue and single background writer (requests never wait for the disk), path length counted after encoding.
- Health checks are rate limited like any path; the healthy readiness answer is cached (`Tidhold:Health:CacheDuration`).
- IPv6 clients counted per /64; `ExemptPaths` validated; `ForwardLimit` configurable for a CDN in front of the proxy.
- fail2ban docs: `ignoreip`, logrotate, IPv6 limit.

## Next

- Lot T2: accounts, passkeys and TOTP, groups, SQLite migrations with backup, progressive lockout and block list (moved from T1: they need the database and accounts). Sign-in events go to the security log and the fail2ban filter.
- Not yet tested against a real fail2ban: run `fail2ban-regex` on the proxy machine at the first deployment.
