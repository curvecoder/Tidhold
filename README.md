# Tidhold

Tidhold is a self-hosted file cloud that stays light in memory: files, shares between users and expiring public links, in one process, behind your own reverse proxy.

> Status: early development, not yet tried in production. See [the roadmap](docs/ROADMAP.md).

## Design

- One ASP.NET Core process serves the API and a compiled Svelte interface. No PHP, Redis, cron or separate database server.
- SQLite holds the metadata. Files stay on disk, in storage locations you can change from the interface.
- Security first: real client address behind the proxy, a security log ready for fail2ban or CrowdSec, rate limits, passkeys and two-factor sign-in, scripted security tests.
- Updates install side by side and roll back in one step.
- A chat between accounts and groups, which the administrator can switch off. Messages arrive live, without a client library.
- Earlier versions of a replaced file, kept for a set time and restored from the file panel.
- A search by name from the top bar, in your files and in the folders shared with you.
- WebDAV, to mount your files on a computer or in a phone app, with app passwords that open the files only and can be revoked one by one. Folders shared with you are under `/dav-shares/`, and a file a device has locked cannot be changed by another until it is released.

The reasons for each choice are in [the architecture decision records](docs/adr/README.md). The [documentation index](docs/README.md) gathers the [user guide](docs/user-guide.md), with a screenshot of each screen, the [architecture](docs/architecture.md) and the operation guides.

## Install

On a Debian or Ubuntu server (a Proxmox LXC container is enough), as root:

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

The script checks the release signature before it installs anything, and updates Tidhold when run again. Release archives and their installation are described in [Install, update and roll back](docs/operations/installation.md). Settings are listed in [the configuration reference](docs/configuration.md). Most of them can also be changed in Administration > Settings. The interface is in English and French. [Add or correct a language](docs/translating.md) explains how to add another. Hardening the container, the proxy and the backups is described in [Harden a Tidhold server](docs/operations/hardening.md). The diagnostics page and alerts by ntfy or e-mail are described in [Diagnostics and notifications](docs/operations/notifications.md). Installing Tidhold on a phone and backing up its photos automatically are described in [Back up a phone's photos](docs/guides/photo-backup.md). Moving accounts, their files, calendars and contacts from Nextcloud is described in [Move from Nextcloud](docs/guides/nextcloud-migration.md). Security tests before a release are described in [Run the security tests](docs/operations/security-tests.md). To report a vulnerability, see [the security policy](SECURITY.md).

## Build from source

Requirements: .NET SDK 10, Node.js 22 or later.

```powershell
npm --prefix web ci
npm --prefix web run build
dotnet run --project src/Tidhold.Server -- --Tidhold:Storage:DataDirectory=C:\TidholdData
```

`./verify.ps1` runs the full quality pipeline: formatting, type checks, dependency audits, tests and the SonarQube quality gate. Its browser tests run the server in HTTPS with the .NET development certificate, which must be trusted once per machine: `dotnet dev-certs https --trust`.

## License

Tidhold is free software under the [GNU Affero General Public License v3.0](LICENSE). Whoever offers a modified version
to users over a network must publish its source code.
