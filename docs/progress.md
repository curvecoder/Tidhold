# Progress

## 2026-12-18: lot T0 done

- Solution `Tidhold.slnx` (.NET 10): `src/Tidhold.Server`, `tests/Tidhold.Server.Tests`, `tests/Tidhold.Architecture.Tests`, `tests/Tidhold.Tests.E2E`. Tests run on Microsoft.Testing.Platform (`global.json`), xunit v3, coverage with `coverlet.MTP`.
- Build outputs, test results and coverage go to `<ARTIFACTS_ROOT>/Tidhold` (default `D:\Claude\Temp\Tidhold`).
- Server: `Tidhold:Storage:DataDirectory` validated at startup, `/health/live` (no check) and `/health/ready` (data directory writable), security headers with a strict CSP, static interface with fallback to `index.html`.
- Interface: Svelte 5 + TypeScript in `web/`, built into `src/Tidhold.Server/wwwroot` (ignored by Git); shows the server readiness.
- `verify.ps1`: npm ci, dotnet format, svelte-check, npm audit, interface build, Release build with warnings as errors, vulnerable NuGet packages, Vitest, xUnit and Playwright tests, SonarQube. Last run: Quality Gate PASSED, coverage 98 %.

## Next

- Lot T1 (see `ROADMAP.md`). `MapFallbackToFile` will have to leave unknown `/api` routes as 404 once the API exists.
