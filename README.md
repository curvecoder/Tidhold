# Tidhold

[Version française](README.fr.md)

With Tidhold, your files stay at home and you can reach them from anywhere. Install it on your own server: each user gets
a space there, open from a browser, a phone or a computer.

A small server is enough. With one processor and 512 MB of memory, Tidhold covers the needs of a family
([see the measurements](docs/operations/capacity.md)).

> The project is still young. Keep a backup of your files somewhere else. The [roadmap](docs/ROADMAP.md) shows what is
> done and what is planned.

## What you can do

- **Share** a folder with other users, or send a link to someone who has no account. The link expires on the date you
  choose.
- **Go back**: when a file is replaced, its earlier version stays available for a time the administrator chooses.
- **Find a file** by its name, in your folders and in those shared with you.
- **Chat** with the other users, one to one or in a group. The administrator can switch this off.
- **Open your files in other applications**, on a computer or a phone, through WebDAV. Each device has its own password,
  which you can delete without touching the others.
- **Synchronise a folder of your computer** with Tidhold Sync, on Windows or Linux. This application is still on trial
  ([see its guide](docs/guides/tidhold-sync.md)).

The [user guide](docs/user-guide.md) shows each screen, with screenshots.

## What matters to the administrator

- **Little to install.** Tidhold is one program with a SQLite database. No PHP, Redis, cron job or database server. It
  goes behind your reverse proxy.
- **Ordinary files.** They are stored on the disk as they are. The interface lets you change where.
- **Security.** Two-factor sign-in, passkeys, rate limits, and a log that fail2ban and CrowdSec can read. The
  [results of the security tests](docs/operations/security-results.md) are published, with their limits.
- **Updates that never leave you stuck.** The previous version stays installed, and one command brings it back.

The [documentation](docs/README.md) gathers all the guides. The [architecture](docs/architecture.md) describes how it
works inside, and the [architecture decision records](docs/adr/README.md) give the reasons.

## Install

On a Debian or Ubuntu server (a Proxmox LXC container is enough), as root:

```sh
curl -fsSLO https://raw.githubusercontent.com/curvecoder/Tidhold/main/deploy/get-tidhold.sh
sh get-tidhold.sh
```

The script checks the release signature before it installs anything. Later, `tidholdctl update` updates Tidhold.

For more:

- [Install, update and roll back](docs/operations/installation.md) describes the release archives and their installation.
- [The configuration reference](docs/configuration.md) lists every setting. Most of them can also be changed in Administration > Settings.
- The interface is in English and French. [Add or correct a language](docs/translating.md) explains how to add another.
- [Harden a Tidhold server](docs/operations/hardening.md) covers the container, the proxy and the backups.
- [Diagnostics and notifications](docs/operations/notifications.md) describes the diagnostics page and the alerts by ntfy or e-mail.
- [Protect a folder](docs/guides/protected-folders.md) explains how to keep photos or archives from being changed or deleted.
- [Back up a phone's photos](docs/guides/photo-backup.md) explains how to install Tidhold on a phone and back up its photos automatically.
- [Move from Nextcloud](docs/guides/nextcloud-migration.md) explains how to move accounts, their files, calendars and contacts.
- [Run the security tests](docs/operations/security-tests.md) describes the checks to make before a release.
- To report a vulnerability, see [the security policy](SECURITY.md).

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
