# Tidhold

Tidhold is a self-hosted file cloud that stays light in memory: files, shares between users and expiring public links, in one process, behind your own reverse proxy.

> Status: early development. Nothing is usable yet; see [the roadmap](docs/ROADMAP.md).

## Design

- One ASP.NET Core process serves the API and a compiled Svelte interface. No PHP, Redis, cron or separate database server.
- SQLite holds the metadata; files stay on disk, in storage locations you can change from the interface.
- Security first: real client address behind the proxy, a security log ready for fail2ban or CrowdSec, rate limits, passkeys and two-factor sign-in, scripted security tests.
- Updates install side by side and roll back in one step.

The reasons for each choice are in [the architecture decision records](docs/adr/README.md).

## Build from source

Requirements: .NET SDK 10, Node.js 22 or later.

```powershell
npm --prefix web ci
npm --prefix web run build
dotnet run --project src/Tidhold.Server -- --Tidhold:Storage:DataDirectory=C:\TidholdData
```

`./verify.ps1` runs the full quality pipeline: formatting, type checks, dependency audits, tests and the SonarQube quality gate. Its browser tests run the server in HTTPS with the .NET development certificate, which must be trusted once per machine: `dotnet dev-certs https --trust`.
