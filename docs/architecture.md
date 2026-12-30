# Architecture

[Documentation](README.md) · [Version française](architecture.fr.md)

This document explains how Tidhold is built: its parts, the path of a request, where data lives, how it is protected,
what runs in the background, how releases are installed and how the code is tested. The reasons behind each choice are in
the [architecture decision records](adr/README.md). Settings are listed in the [configuration reference](configuration.md).
How to use the application is described in the [user guide](user-guide.md).

## 1. Purpose and constraints

Tidhold is a self-hosted file cloud for a family: files, shares between accounts, public links, a chat and WebDAV access,
served from a small Linux container behind a reverse proxy. The design follows from a few constraints:

- **One process.** One ASP.NET Core server (.NET 10) serves the API, the compiled Svelte interface, WebDAV and the
  public link pages. There is no PHP, no Redis, no cron and no separate database server. Background work runs inside the
  same process.
- **Low memory.** The service runs with the workstation garbage collector (`DOTNET_gcServer=0`), costly jobs such as
  thumbnails and document conversions are bounded in number, and the chat and WebDAV can be switched off when they are
  not used.
- **SQLite for metadata, files on disk.** The files stay as plain files in folders, so they can be read and backed up
  without Tidhold.
- **Security first.** The server faces the Internet through the proxy. Every limit is a setting with a safe default,
  checked at start, and an instance refuses what it does not expect. See [Security model](#5-security-model).

## 2. Components

```mermaid
flowchart LR
    browser["Browser or phone<br/>installable app, service worker"]
    davClient["WebDAV clients<br/>app passwords"]
    proxy["Reverse proxy<br/>Nginx Proxy Manager, TLS"]

    subgraph host["Linux host or LXC container"]
        systemd["systemd<br/>tidhold.service"]
        ctl["tidholdctl<br/>update, rollback, status, prune"]
        settings["/etc/tidhold<br/>tidhold.json, tidholdctl.json,<br/>release-signing.pub"]

        subgraph server["Tidhold.Server, one Kestrel process"]
            pipeline["Request pipeline<br/>Network, Blocking, Security, Accounts"]
            features["Feature endpoints<br/>Accounts, Administration, Groups, Files,<br/>Links, Previews, Chat, Dav, Sync, Calendars,<br/>Activity, Push, Api"]
            shared["Shared services<br/>Data, Storage, Settings, Operations,<br/>Health, Localization, Hosting, Interface"]
        end

        db[("SQLite<br/>tidhold.db")]
        data[("Data folder and<br/>storage locations")]
        thumb["Thumbnail process<br/>same program, libvips,<br/>in bubblewrap"]
        office["LibreOffice<br/>in bubblewrap"]
    end

    browser -- HTTPS --> proxy
    davClient -- HTTPS --> proxy
    proxy -- HTTP --> pipeline
    pipeline --> features
    features --> shared
    shared --> db
    shared --> data
    features -- "copy of one image" --> thumb
    features -- "copy of one document" --> office
    systemd -- "runs tidhold-start" --> server
    settings --> server
    ctl -- "restart, start, stop" --> systemd
    ctl -- "health and smoke checks" --> pipeline
```

The interface is a Svelte 5 application in `web/`, compiled by Vite into `src/Tidhold.Server/wwwroot` and served as
static files by the server ([ADR 0001](adr/0001-aspnet-core-api-with-svelte-interface.md)). It routes in the URL
fragment and talks to the server through one API client ([ADR 0007](adr/0007-interface-routing-and-api-client.md)). Its
service worker keeps only the application shell, never files, listings or API answers
([ADR 0035](adr/0035-installable-app.md)). The pages a public link opens are rendered by the server itself, without
script.

The server is a modular monolith ([ADR 0002](adr/0002-modular-monolith.md)). Each folder of `src/Tidhold.Server` holds
one feature with its endpoints, services, settings classes and registration methods (`AddTidhold...` and
`MapTidhold...`), which `Program.cs` calls in turn. Chat, WebDAV and calendars can be switched off. A module switched off maps no
route, and the interface hides it.

| Folder | Responsibility |
|--------|----------------|
| `Access` | Allowed networks of administration and of the signed-in area, kept in the database, and their recovery request read at start. |
| `Accounts` | ASP.NET Core Identity, sign-in with password, second factor and passkey, first administrator with a setup code, invitations and password reset links, sessions, anti-forgery check. |
| `Activity` | Activity feed of each account, link expiry notices, digests by e-mail or ntfy. |
| `Administration` | User administration, account deletion, access rule for administration, optional OpenAPI document. |
| `Api` | API tokens and their rights, service accounts, addresses under `/api/v1/`, format of the errors. |
| `Blocking` | Block list of networks, kept in memory and edited from administration, automatic bans after repeated lockouts, purge of expired entries. |
| `Calendars` | Calendars and address books of each account over CalDAV and CardDAV (`/dav-principal/`, `/dav-calendars/`, `/dav-contacts/`), sharing them with accounts and groups ([ADR 0045](adr/0045-calendars-and-contacts.md)). |
| `Chat` | Conversations and messages, live delivery over server-sent events. |
| `Data` | Entity Framework Core model on SQLite, migrations, migration at start, database backups, database health check. |
| `Dav` | WebDAV on the home (`/dav/`) and on shared folders (`/dav-shares/`), app passwords, locks. |
| `Emergency` | Lockdown of the server and recovery of an administrator account, asked for by `tidholdctl`. |
| `Files` | Homes, folders, uploads, downloads, shares, trash, versions, quotas, search by name, storage locations, moving a home between locations. |
| `Groups` | Groups of accounts, used by shares and chat. |
| `Health` | `/health/live` and `/health/ready`, and the checks behind them. |
| `Hosting` | Administrator's settings file named by `TIDHOLD_SETTINGS`, list of the modules switched on. |
| `Interface` | Serving the compiled interface and its fallback page. |
| `Links` | Public links and drop links, the pages and downloads a visitor reaches under `/s/`. |
| `Localization` | Server texts in the account's language, read from the interface's language files. |
| `Network` | Forwarded headers from trusted proxies, rate limiting per account and per address. |
| `Nextcloud` | The part of the Nextcloud import made in the server: account, calendars and contacts. |
| `Operations` | Diagnostics page, error count, alerts by ntfy, e-mail or webhook, report of a failed update. |
| `Passwords` | Argon2id hashing, number of checks at the same time, refusal of well-known passwords. |
| `Previews` | Thumbnails, document previews, media served to the browser, the preview cache. |
| `Push` | Notifications sent to browsers and phones (Web Push). |
| `Security` | Security headers, HSTS, security log, Data Protection keys, random tokens. |
| `Settings` | Settings edited from administration, stored in the database. |
| `Storage` | Data directory, its start-up check and free space. |
| `Sync` | What Tidhold Sync needs: journal of changes, signal of a change, uploads in parts, original date of files. |

`src/Tidhold.Ctl` is `tidholdctl`, the release control tool described in [Update and rollback](#7-update-and-rollback).
`deploy/` holds the installation scripts, the systemd unit, the launchers, the sandbox wrappers and the fail2ban filter
and jail.

## 3. Request pipeline

`Program.cs` builds the pipeline below.

1. **Forwarded headers** (`UseTidholdForwardedHeaders`). First, so that every later step sees the client address and
   scheme sent by a trusted proxy. `X-Original-*` headers sent by a client are removed. `X-Forwarded-For` and
   `X-Forwarded-Proto` are applied only from the proxies declared in `Tidhold:ReverseProxy`, and not at all while none is
   declared. An undeclared address that sends them is reported once in the log.
2. **API version and routing** (`UseTidholdApiVersionPaths`, `UseRouting`). An address of the stable API, such as
    `/api/v1/files/list`, becomes the internal route `/api/files/list`. Routing comes right after, so the next steps know
    the endpoint a request is going to.
3. **Exception handler.** Turns an unhandled exception into an error answer. A malformed request body keeps its 400
   instead of becoming a 500.
4. **Block list** (`UseTidholdBlockList`). A blocked network gets a 403 and no further work, and the event goes to the
   security log. It sits inside the exception handler, so a database failure while reading the list is answered like
   any other error.
5. **Error bodies** (`UseTidholdProblemBodies`). An API error without a body gets one in `problem+json`.
6. **Allowed networks** (`UseTidholdSignedInArea`). When the administrator limits the signed-in area to some networks,
    requests from elsewhere stop here.
7. **Security headers** (`UseSecurityHeaders`). Adds the configured headers to every answer, and `Cache-Control:
   no-store` to API answers that set no caching of their own.
8. **HSTS**, outside the development environment.
9. **Authentication.** Reads the session cookie of ASP.NET Core Identity.
10. **WebDAV sign-in** (`UseTidholdDavSignIn`), when WebDAV is on. A request under `/dav/`, or under the calendar and
   contact roots, is signed in with its app password alone, and a session cookie sent along is dropped, so a browser
   session never opens WebDAV, calendars or contacts.
11. **API tokens** (`UseTidholdApiTokens`). Checks the token of the request and the rights it gives.
12. **Rate limiter.** After authentication, so that a signed-in request counts against its account and the others against
   their address.
13. **Refusal of plain HTTP** (`UseTidholdPlainHttpGuard`). Signing in works over HTTPS only. Tidhold says so instead of
    showing a page that could not work.
14. **Interface files** (`UseTidholdInterfaceFiles`). The compiled interface is public and served before authorization.
   Files under `/assets`, whose names carry a hash of their content, are cached for a long time. The other files are
   checked on every visit, so an update reaches the browser at once.
15. **Anti-forgery check** (`UseAntiforgeryHeaderCheck`). An API request that changes state must carry the anti-forgery
    token in the `X-XSRF-TOKEN` header. ASP.NET Core only checks form posts by itself, and the interface sends JSON.
16. **Authorization.** The fallback policy requires a signed-in user on every endpoint that does not say otherwise.
17. **Output cache.** Used by the readiness check only.
18. **Endpoints**, mapped feature by feature: health, accounts, administration, groups, files, public links, previews,
    chat, WebDAV, synchronisation, calendars and contacts, activity, notifications, API. An unknown `/api/` route answers 404 in `problem+json`. Any other unknown path opens the
    interface's `index.html`.

## 4. Storage model

SQLite holds the metadata: accounts, shares, links, trash entries, versions, settings, chat messages and activity
([ADR 0003](adr/0003-storage-model.md)). The database runs in write-ahead log mode. Files are plain files on disk, in
storage locations. The first location, named `Default`, is the `files` folder of the data directory. An administrator
can add other locations, for example on another disk, and move a user's home from one to another
([ADR 0013](adr/0013-moving-a-home-between-locations.md)). Every path a user sends goes through one class,
`FileAccessPolicy`, which turns a user, a space and a relative path into a path on disk
([ADR 0008](adr/0008-file-storage-and-access.md)).

The data directory (`Tidhold:Storage:DataDirectory`, `/var/lib/tidhold` in the shipped settings) is laid out as follows,
with the default settings:

```text
/var/lib/tidhold/
├── tidhold.db                  database (Tidhold:Database:FileName)
├── backups/                    copies of the database made before a migration
├── keys/                       Data Protection keys, readable by the service account only
├── logs/security.log           security log read by fail2ban
├── cache/
│   ├── thumbnails/             WebP thumbnails
│   ├── documents/              documents converted to PDF
│   └── work/<id>/              copy of one source while a sandboxed process works on it
├── setup-code                  only while no account exists
├── update-failure.json         left by tidholdctl after a rolled-back update, read at the next start
└── files/                      the Default storage location
    ├── homes/<user id>/        each user's home
    ├── trash/<user id>/<entry id>/<name>     a deleted file or folder
    ├── trash/<user id>/<version id>/content  an earlier version of a replaced file
    ├── trash/.restoring/       entries being restored
    ├── deleted/<record id>/home, trash       files of a deleted account
    ├── .tidhold-location-<id>  proves that the right disk is mounted
    ├── .uploads/<id>.part      uploads under way
    ├── .uploads/<id>.resume    large files sent in parts, until they are whole
    ├── .moves/<move id>/       a home being copied here
    └── .moved/<move id>/       a home set aside after it was moved away
```

Every storage location has the same layout below its root. The trash and the earlier versions of a file stay in the
location of the home they come from, so a delete is a rename on the same disk
([ADR 0019](adr/0019-trash.md), [ADR 0028](adr/0028-file-versions.md)). An upload is written to `.uploads` first and
moved into place once fully received, so a cut-off transfer never leaves half a file in a home. A deleted account's home and
trash are set aside under `deleted/` until an administrator removes them
([ADR 0020](adr/0020-account-deletion.md)). The quota of an account counts its home, its trash and its unfinished uploads
([ADR 0021](adr/0021-storage-quotas.md)).

On Linux, the folder a disk is mounted on still exists, empty, when the disk is absent. The `.tidhold-location-<id>` file
tells the two apart: when it is missing, the location counts as unavailable, and nothing is read from it or written to it
([ADR 0059](adr/0059-tidhold-sync-client.md)).

Outside the data directory:

| Path | Content |
|------|---------|
| `/etc/tidhold/tidhold.json` | Administrator's settings, named by `TIDHOLD_SETTINGS`. They override `appsettings.json`, and environment variables override them. |
| `/etc/tidhold/tidholdctl.json` | Settings of `tidholdctl`. |
| `/etc/tidhold/release-signing.pub` | Public key that must have signed every release installed. |
| `/opt/tidhold/` | Releases side by side, the launchers and `tidholdctl` (see [Update and rollback](#7-update-and-rollback)). |

Settings changed in administration are stored in the database and applied on top of the files. Those that would open the
server, move its data or weaken its protections can only be set in the settings file
([ADR 0024](adr/0024-settings-from-the-administration.md)).

## 5. Security model

The baseline is in [ADR 0005](adr/0005-security-baseline.md). The administrator's part (container, proxy, firewall,
backups) is described in [Harden a Tidhold server](operations/hardening.md). Vulnerabilities are reported as described in
the [security policy](../SECURITY.md).

### Accounts and sign-in

Accounts use ASP.NET Core Identity ([ADR 0006](adr/0006-accounts-and-sign-in.md)). Passwords have a minimum length and no
composition rule. The first administrator can only be created with a one-time setup code, written to the data folder and
the journal while no account exists, so a fresh instance cannot be claimed by someone else. Other accounts are created
by an administrator, and their owner sets the password from an invitation link. The session cookie and the other cookies
are `Secure`, `HttpOnly` and `SameSite=Strict`, and their names carry the `__Host-` prefix by default. A session lasts
`Tidhold:Accounts:SessionLifetime` and is checked against its account at a set interval, so a password change, "sign
out everywhere" or a disabled account ends the other sessions.

Second factors are an authenticator app (TOTP) with recovery codes, and passkeys. A passkey sign-in counts as two
factors. Once an account has a second factor, changing any of them asks for the password and a current factor again
(ADR 0077).

### Protection against guessing

- An account is locked after `Tidhold:SignInProtection:AccountMaxFailures` failures, and an address after
  `AddressMaxFailures` failures whatever accounts it tries. Each consecutive lockout doubles, up to a maximum.
- Password checks run one at a time per address and per account, so a burst of parallel guesses cannot get around the
  counts.
- When the account does not exist or is locked, the server still spends the time of a password check, so the response
  time does not tell which user names exist.
- The rate limiter allows `Tidhold:RateLimiting:PermitLimit` requests per window: per account once signed in, otherwise
  per address. Synchronisation with an app password has a count of its own, `Tidhold:RateLimiting:SyncPermitLimit`
  ([ADR 0062](adr/0062-request-limit-of-the-synchronisation.md)). IPv6 clients are counted per `/64` network by default. A rejected request gets 429 with `Retry-After`.
- The block list refuses whole networks before any other work. An address locked out again and again is added to it for a while ([ADR 0039](adr/0039-allowed-networks-and-automatic-bans.md)).
- When the signed-in area list is not empty, every request from outside it gets 403, except the link pages and the health checks.

### Security log and fail2ban

Failed sign-ins, failed second factors and passkeys, rejected setup codes and link tokens, wrong link passwords, wrong
app passwords, blocked addresses and rate limit rejections are written to `logs/security.log` in a stable format. One
background writer owns the file, so a request never waits for the disk. `deploy/fail2ban` holds a filter and a jail for
it ([fail2ban](operations/fail2ban.md)). An unknown public link is logged but left out of the filter, since any web page
can make a browser request a dead link.

### Administration

Administration answers only from the networks in `Tidhold:Administration:AllowedNetworks` (every network while the list
is empty), only to an account that holds the administrator role, read from the database at each request, and only when
the session was opened with a second factor or a passkey. An administrator without a second factor cannot open it.

### WebDAV and app passwords

WebDAV accepts HTTP Basic with an app password only ([ADR 0027](adr/0027-webdav-with-app-passwords.md)). An app password
is 160 random bits, shown once, stored as a SHA-256 hash, and opens the files only. Each one can be revoked on its own.
A wrong app password counts against the address like a wrong sign-in.

An app password made for calendars and contacts opens those only, and never a file
([ADR 0045](adr/0045-calendars-and-contacts.md)). A folder-limited password opens no calendar. CalDAV and CardDAV
requests are parsed with DTDs prohibited and no resolver, within size limits on each request and each stored object,
and a body nested deeper than 32 elements is refused before it is loaded. Events and cards count in the storage quota
of the collection's owner, and reports read objects by batches.
Every collection is opened through its owner or a grant to the caller or one of their groups, and anything else
answers 404, so an account cannot learn that another account's calendar exists.

A synchronisation client signs in the same way and stays in the folder of its app password
([ADR 0059](adr/0059-tidhold-sync-client.md)). The server calls an entry missing only when the disk says so. What it cannot
read or open is `unavailable`, and `/dav-sync/tree` ends with a line that says the listing is complete, left out when the
disk went away or the home moved meanwhile. A cut listing therefore never passes for deleted files.

### Public links and drop links

A public link carries a token of 256 random bits. Only its SHA-256 hash is stored, and the token is shown once. Every
link has an expiry date, and may have a password (hashed with the Identity password hasher) and a download limit
([ADR 0010](adr/0010-public-links.md)). Wrong passwords on one link lock that link for a while, whatever addresses they
come from. A drop link lets visitors send files into a folder, up to a total size
([ADR 0032](adr/0032-drop-links.md)). The visitor pages contain no script, and a downloaded file is always sent as an
attachment of an opaque type, so a stored HTML or SVG file never runs in the application's origin.

### HTTP headers

Every answer carries the headers of `Tidhold:SecurityHeaders`. The defaults are:

```text
Content-Security-Policy: default-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'; object-src 'none'
X-Content-Type-Options: nosniff
X-Frame-Options: DENY
Referrer-Policy: no-referrer
Cross-Origin-Opener-Policy: same-origin
Cross-Origin-Resource-Policy: same-origin
Cross-Origin-Embedder-Policy: require-corp
Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=(), bluetooth=()
```

HSTS is sent by the server, so the proxy must not add it a second time. The interface loads no external script or
stylesheet, which an architecture test checks.

### Sandboxed helpers

A crafted image or document must never reach the server's memory ([ADR 0018](adr/0018-thumbnails-in-a-separate-process.md)).

- **Thumbnails.** The server starts its own program with `--make-thumbnail` and a work folder holding a copy of one
  image. That process decodes it with libvips, writes a WebP thumbnail and exits. Its environment is cleared except for a
  few variables such as `PATH` and `LANG`. When bubblewrap can build a sandbox on the machine, `get-tidhold.sh` installs
  `/usr/local/bin/tidhold-thumbnail` and sets `Tidhold:Thumbnails:SandboxCommand` to it. The process then runs with no
  network, no other process in sight, the system and the server program read-only, and of the data only its work folder.
- **Office documents.** `Tidhold:Previews:LibreOfficePath` points to `tidhold-soffice`, which runs LibreOffice in
  bubblewrap the same way, with its own profile and a copy of one document
  ([ADR 0011](adr/0011-thumbnails-and-previews.md), [previews](operations/previews.md)).
- After each run the wrapper deletes links, pipes and other special files left in the work folder, so the server only
  reads regular files from it. The size of each result, the time of each run and the number of runs at once are
  bounded by settings.

The systemd unit adds its own limits: a dedicated `tidhold` account with no privilege, a read-only system except the data
folder, a reduced set of system calls and no outbound address outside the local networks.

### Keys and secrets at rest

Data Protection keys, which protect the session cookies and the anti-forgery tokens, are kept in `keys/` under a fixed
application name, so each release reads what the previous one protected
([ADR 0016](adr/0016-data-protection-keys.md)). The folder is created for the service account only, and the server
refuses to start when it cannot write to it. On Linux the keys themselves are not encrypted, which is why the folder
rights matter. With these keys the server encrypts the second-factor secrets kept by Identity and the secret settings
stored in the database, so a copy of the database alone gives neither away. Files are left to disk encryption
([ADR 0022](adr/0022-secrets-at-rest.md)).

### Signed releases

Each release publishes `SHA256SUMS.txt` and its ECDSA signature `SHA256SUMS.txt.sig`. `tidholdctl` checks the signature
with the key installed once in `/etc/tidhold/release-signing.pub`, never with a key inside the new archive, then checks
the archive against the checksums ([ADR 0017](adr/0017-signed-releases.md)). `get-tidhold.sh` carries the same public key
and checks the download with it before it runs anything.

## 6. Background services

Hosted services start in the order they are registered, before the server answers its first request. Their settings are
in the [configuration reference](configuration.md).

| Service | Folder | When | What it does |
|---------|--------|------|--------------|
| `DataDirectoryStartupCheck` | `Storage` | At start | Creates the data directory on first run and stops the start when it cannot be written. |
| `KeyFolderStartupCheck` | `Security` | At start | Stops the start when the keys folder cannot be written. |
| `DatabaseMigrator` | `Data` | At start | Copies the database to `backups/` when the release changes an existing schema, then migrates it. Keeps `Tidhold:Database:BackupsToKeep` copies. |
| `StorageLocationMarkerStartup` | `Files` | At start | Marks the disks of locations made by an earlier version, and logs a location whose disk is not the one Tidhold knows. |
| `UploadLeftoverStartup` | `Files` | At start | Deletes the partial files of uploads cut off by a stop or a crash. |
| `TrashPurgeWorker` | `Files` | At start, then every `Tidhold:Trash:PurgeInterval` | Removes what a stop left half-way in the trash, then deletes the trash entries, the earlier versions, the lines of the change journal and the unfinished uploads past their retention. |
| `HomeMoveWorker` | `Files` | At start, then on demand | Recovers a move left half-way, then runs the queued home moves one at a time. |
| `PreviewCacheTrimmer` | `Previews` | At start, then every `Tidhold:Thumbnails:CacheTrimInterval` | Removes leftover work folders, then trims the thumbnail and document caches to their maximum sizes, least recently used first. |
| `SecretsAtRestUpgrade` | `Accounts` | At start | Encrypts the second-factor secrets an earlier version wrote in clear. |
| `SetupCodeIssuer` | `Accounts` | At start | Creates the setup code while no account exists, or removes one left from before the first account. |
| `SecurityLogWriter` | `Security` | Continuously | Writes the queued security events to the security log. |
| `UserRequestLimitsLoader` | `Network` | At start | Loads the request limits given to single accounts. |
| `ComposedNamesStartup` | `Files` | At start, once | Writes in composed form the accented names that versions before 0.11 kept as Macs send them. |
| `AllowedNetworksClearRequest`, `LockdownRequest`, `AdministratorRecoveryRequest`, `NextcloudImportRequest` | `Access`, `Emergency`, `Nextcloud` | At start | Apply what `tidholdctl` asked for in a file: emptying the allowed networks, locking the server down, recovering an administrator, importing a Nextcloud account. |
| `AutoBanWorker` | `Blocking` | Continuously | Counts the lockouts each address causes and bans the one that reaches the limit. |
| `BlockListPurgeWorker` | `Blocking` | At regular intervals | Deletes the blocks whose duration has passed. |
| `ChatRetentionWorker` | `Chat` | At regular intervals | Deletes the messages older than the time the administrator chose. |
| `ExpiredLinkCleanupWorker` | `Links` | At regular intervals | Deletes the public links that expired long ago. |
| `PushWorker` | `Push` | Continuously | Sends the waiting notifications, a few at a time. |
| `OperationsMonitor` | `Operations` | At start, then every `Tidhold:Notifications:CheckInterval` | Sends an alert for an update that was rolled back, then runs the health checks and the error count and alerts by ntfy, e-mail or webhook ([notifications](operations/notifications.md)). |
| `StoredSettingsNotice` | `Settings` | At start | Writes in the journal that the values changed in administration are set aside, when the settings file asks for it. |
| `ActivityWorker` | `Activity` | Every `Tidhold:Activity:ScanInterval` and `Tidhold:Activity:DeliveryInterval` | Tells owners about links about to expire and deletes entries past the retention, and sends the digests. |

A pass that fails on a busy database or an unreadable folder is logged and tried again at the next interval. It never
stops the server.

## 7. Update and rollback

Releases are installed side by side and the active one is named in a file
([ADR 0004](adr/0004-updates-and-rollback.md), [ADR 0012](adr/0012-release-control-tool.md)):

```text
/opt/tidhold/
├── releases/<version>/      server/, ctl/tidholdctl, deploy/, release.json
├── current-release          version of the active release
├── previous-release         version of the release before it
├── restore-unfinished       present while a restore has not ended well
└── bin/                     tidhold-start (run by systemd) and tidholdctl
```

`tidhold-start` reads `current-release` and starts that release's server, so switching release is rewriting one file
and restarting the service. Each pointer file is replaced by a rename, so a reader never sees half a name. A lock file
keeps two `tidholdctl` operations from running at once.

`tidholdctl update <archive>`:

1. Copies the archive and its two signature files into a private folder and works on that copy only.
2. Checks the signature, then the checksum, then extracts the release, refusing the running version, the previous one
   and an older one unless `--allow-downgrade` is given.
3. Names the new release in `current-release` and the old one in `previous-release`, then restarts the service. At its
   start the new server backs up the database before it migrates it.
4. Waits for `/health/ready`, then checks that the interface answers, that the API refuses a call without sign-in and
   that an unknown public link gives 404.

If a check fails, the tool returns to the old release, restarts it and leaves `update-failure.json` in the data folder,
so the server sends an alert at its next start. Migrations add to the schema in one release and remove in the next, so
the previous release runs on the migrated database. `tidholdctl rollback` returns to the previous release.
`rollback --restore-database` also stops the service, sets the current database aside and puts back the backup written
before the migration. `status` shows the releases and whether the server answers, and `prune` deletes old releases
beyond `Tidhold:Releases:ReleasesToKeep`.

`src/Tidhold.Sync` is the engine of Tidhold Sync, the synchronisation client. `src/Tidhold.Sync.Cli` runs it without a window
and `src/Tidhold.Sync.Desktop` in an Avalonia application. The client talks to the server through WebDAV and the `/dav-sync/`
routes only: the content of a folder, the journal of changes, uploads in parts, the signal of a change, and the identity of
the folder the password opens. Its rules are in [ADR 0059](adr/0059-tidhold-sync-client.md), its packages and updates in
[ADR 0060](adr/0060-packages-and-updates-of-tidhold-sync.md). Each linked folder has its own database and its own rounds
([ADR 0061](adr/0061-several-folders-in-tidhold-sync.md)).

`deploy/install.sh` creates the `tidhold` account and the folders, installs the service and the release key, then lets
`tidholdctl` install the first release. `deploy/get-tidhold.sh` downloads, checks and installs or updates in one
command. `tidholdctl update` alone runs the copy that came with the installed release, which goes on with the one of the new
release once it is checked ([ADR 0064](adr/0064-update-command-with-the-script-of-the-release.md)). Both are described in [Install, update and roll back](operations/installation.md).

From version 1.0, an update keeps four things compatible within version 1 ([ADR 0054](adr/0054-what-1-0-keeps-compatible.md)),
each held by a test that fails the build:

- the API under `/api/v1`, compared with its published copy `docs/api/openapi-v1.json`;
- the database migrations, listed with their fingerprint in `compatibility/migrations.txt`, so a recorded one never changes;
- the setting names, listed in `compatibility/settings.txt`, so the settings file of an installed server keeps working;
- the layout of backups, whose `manifest.json` carries a format number.

## 8. Testing strategy

`./verify.ps1` is the gate for every change. Its steps:

1. Restore the .NET tools and the interface packages.
2. Check the formatting (`dotnet format`), the interface types (`svelte-check` and `tsc`) and `npm audit`.
3. Start the SonarScanner analysis.
4. Build the interface, then the solution in Release with warnings as errors, and look for vulnerable packages.
5. Run the interface tests, then every .NET test project with coverage, after checking that the .NET development
   certificate is trusted.
6. Send the results to SonarQube and wait for the quality gate, which must pass.

GitHub runs the same script without SonarQube for each push to `main` and each pull request
([ADR 0065](adr/0065-verification-on-github.md)).

| Suite | What it covers |
|-------|----------------|
| `tests/Tidhold.Server.Tests` | Unit tests and integration tests of the server through `WebApplicationFactory`, on a throwaway data folder: authorization of the routes, sign-in protections, files, shares, links, WebDAV, previews with a fake sandbox and a fake LibreOffice, settings, health. |
| `tests/Tidhold.Ctl.Tests` | `tidholdctl`: command line, settings, signature and checksum checks, update and rollback against fake service commands and servers, and the packaging tool that builds and signs release archives. |
| `tests/Tidhold.Architecture.Tests` | NetArchTest rules (no catch-all names or namespaces, no self-praising names) and source scans: no warning suppression, no empty `catch`, no console or ambient clock, no external script in the interface, test naming. `ConfigurationRulesTests` checks that every setting is in `appsettings.json` and in the configuration reference in both languages. `ProseRulesTests` checks that no text joins two sentences with a semicolon. `ServiceUnitTests` checks the sandbox needs of the systemd unit. |
| `tests/Tidhold.Tests.E2E` | Playwright with Chromium against a server started on the loopback address in HTTPS with the .NET development certificate. A virtual authenticator, attached through the browser's WebAuthn protocol, signs in with passkeys. Page objects live in `Pages/`. |
| `web/` (vitest) | Unit tests of the interface: API client, router, uploads, forms, the service worker's caching policy. |
| `tests/Tidhold.SecurityScan.Tests` | The tool that seeds a throwaway instance and evaluates the OWASP ZAP, Nuclei, Schemathesis and testssl.sh reports. The scans themselves run before a release with `scripts/Test-Security.ps1` ([security tests](operations/security-tests.md), [ADR 0014](adr/0014-security-test-suite.md)). |
| `tests/Tidhold.Fuzz.Tests` | Replays the seeds and the findings of the fuzz targets of `fuzz/Tidhold.Fuzz` in each build. The fuzzing itself runs on demand with `scripts/Test-Fuzz.ps1`, AFL++ in a Linux container ([fuzzing](operations/security-tests.md#fuzzing-the-parsers), [ADR 0053](adr/0053-fuzzing-the-parsers-and-the-api.md)). |

The screenshots of the documentation are made by `tests/Tidhold.Tests.E2E/DocumentationScreenshotTests.cs`. These tests
carry the trait `Category=Documentation` and are left out of `verify.ps1`. `scripts/Test-Install.ps1` installs a signed
release with `get-tidhold.sh` in a throwaway Debian container and checks that it starts.

## 9. Topics and decisions

| Topic | ADRs |
|-------|------|
| Process, interface and modules | [0001](adr/0001-aspnet-core-api-with-svelte-interface.md), [0002](adr/0002-modular-monolith.md), [0007](adr/0007-interface-routing-and-api-client.md), [0015](adr/0015-visual-design.md), [0035](adr/0035-installable-app.md) |
| Storage and files | [0003](adr/0003-storage-model.md), [0008](adr/0008-file-storage-and-access.md), [0013](adr/0013-moving-a-home-between-locations.md), [0019](adr/0019-trash.md), [0021](adr/0021-storage-quotas.md), [0028](adr/0028-file-versions.md), [0030](adr/0030-search-by-name.md) |
| Sharing and links | [0009](adr/0009-shares-between-users.md), [0066](adr/0066-shares-of-a-single-file.md), [0010](adr/0010-public-links.md), [0032](adr/0032-drop-links.md) |
| Accounts and security | [0005](adr/0005-security-baseline.md), [0006](adr/0006-accounts-and-sign-in.md), [0016](adr/0016-data-protection-keys.md), [0020](adr/0020-account-deletion.md), [0022](adr/0022-secrets-at-rest.md) |
| Previews and media | [0011](adr/0011-thumbnails-and-previews.md), [0018](adr/0018-thumbnails-in-a-separate-process.md), [0033](adr/0033-media-in-the-browser.md), [0058](adr/0058-documents-shown-inside-tidhold-on-phones.md) |
| WebDAV | [0027](adr/0027-webdav-with-app-passwords.md), [0029](adr/0029-webdav-shares-and-locks.md) |
| Chat and activity | [0026](adr/0026-chat-module.md), [0034](adr/0034-activity-and-notifications.md) |
| Operations and settings | [0023](adr/0023-diagnostics-and-notifications.md), [0024](adr/0024-settings-from-the-administration.md) |
| Languages | [0025](adr/0025-interface-languages.md), [0031](adr/0031-server-texts-in-the-accounts-language.md) |
| Releases and updates | [0004](adr/0004-updates-and-rollback.md), [0012](adr/0012-release-control-tool.md), [0017](adr/0017-signed-releases.md) |
| Testing | [0014](adr/0014-security-test-suite.md) |

The plan of the coming work is in the [roadmap](ROADMAP.md). Adding a language is described in
[Add or correct a language](translating.md), and backing up a phone's photos in
[Back up a phone's photos](guides/photo-backup.md).
