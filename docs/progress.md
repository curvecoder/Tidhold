# Progress

## 2026-12-18: lot T0 done

- Solution `Tidhold.slnx` (.NET 10): `src/Tidhold.Server`, `tests/Tidhold.Server.Tests`, `tests/Tidhold.Architecture.Tests`, `tests/Tidhold.Tests.E2E`. Tests run on Microsoft.Testing.Platform (`global.json`), xunit v3, coverage with `coverlet.MTP`.
- Build outputs, test results and coverage go to `<ARTIFACTS_ROOT>/Tidhold`.
- Server: `Tidhold:Storage:DataDirectory` validated at startup, `/health/live` (no check) and `/health/ready` (data directory writable), security headers with a strict CSP, static interface with fallback to `index.html`.
- Interface: Svelte 5 + TypeScript in `web/`, built into `src/Tidhold.Server/wwwroot` (ignored by Git). Shows the server readiness.
- `verify.ps1`: npm ci, dotnet format, svelte-check, npm audit, interface build, Release build with warnings as errors, vulnerable NuGet packages, Vitest, xUnit and Playwright tests, SonarQube. Last run: Quality Gate PASSED, coverage 98 %.

## 2026-12-19: lot T1 done

- Every value is a setting (charter Rule 18): settings classes with `SectionName`, defaults in `appsettings.json`, reference in `docs/configuration.md` / `.fr.md`. `ConfigurationRulesTests` fails on a setting missing from either, on a documented setting the server no longer reads, and on a `TimeSpan.From*` or URL literal outside settings classes (checked by injecting one).
- Forwarded headers trusted only from `Tidhold:ReverseProxy:KnownProxies` / `KnownNetworks`, validated at start. Ignored while both are empty.
- Rate limiting per client address (fixed window, 300 per minute by default, `/health` exempt), `429` with `Retry-After`.
- Security log `logs/security.log` under the data folder, one line per event, path percent-encoded so no field or line can be forged. fail2ban filter and jail in `deploy/fail2ban/`, tested against the lines the server writes. `docs/operations/fail2ban.md` explains why fail2ban runs on the proxy machine.
- Start creates the data folder or stops with a message naming it. `/health/ready` reports `Degraded` below `Tidhold:Storage:MinimumFreeSpaceMegabytes`.
- Errors in problem+json with `traceId`. Unknown `/api/*` routes answer 404 instead of `index.html`.
- Security headers and HSTS configurable.

### Security review of T1 (fixed the same day)

- Flaw found while testing: with `KnownProxies` and `KnownNetworks` both empty, ASP.NET Core's forwarded headers step trusts every sender, so any client could choose its address. Tidhold now applies no forwarded header until a proxy is declared, and warns once when an undeclared address sends `X-Forwarded-For`.
- Security log: one event per client and interval, bounded queue and single background writer (requests never wait for the disk), path length counted after encoding.
- Health checks are rate limited like any path. The healthy readiness answer is cached (`Tidhold:Health:CacheDuration`).
- IPv6 clients counted per /64. `ExemptPaths` validated. `ForwardLimit` configurable for a CDN in front of the proxy.
- fail2ban docs: `ignoreip`, logrotate, IPv6 limit.

## 2026-12-19: lots T2a to T2f done

- T2a: SQLite database `tidhold.db` with EF Core migrations applied at start, after a backup of the database (retention configurable).
- T2b: Identity accounts, first administrator created with a setup code written to the log and `setup-code`, `__Host-` cookie sessions, anti-forgery header on unsafe `/api` requests, progressive lockout per account and per address, a gate that serializes credential checks.
- T2c: authenticator app (TOTP) with recovery codes, passkeys. Sessions opened with two factors carry `amr=mfa`. Once an account has a second factor, only a two-factor session may change them.
- T2d: administration under `/api/admin` (allowed networks, administrator role, two factors required). Invitation and reset links (256-bit tokens, hash stored, single use). Disable and enable. Administrator role. Second factor reset.
- T2e: groups (case-insensitive unique names in Unicode composed form, membership, administration routes, `/api/account/groups`). Block list of networks managed by the administrators, kept in memory, checked right after the forwarded headers, with optional duration. The administrator's own address, the loopback and declared proxies cannot be blocked. `address-blocked` event for fail2ban. A malformed request body now answers 400 instead of 500.
- T2f: Svelte screens for setup, sign-in (password, authenticator code, recovery code, passkey), invitation and reset links, account (password, sessions, authenticator app, recovery codes, passkeys, groups) and administration (users, groups, block list). Routes in the URL fragment so link tokens never reach a log, and the link screen removes the token from the history (ADR 0007). Playwright tests run the server in HTTPS with the trusted .NET development certificate and a virtual authenticator.
- T3: storage locations managed by administrators, user homes created on first use, `RelativePath` and `FileAccessPolicy` as the only way to a path on disk, folder listing and creation, streamed upload through a staging folder and an atomic rename, download as an attachment with ranges (ADR 0008). Guide for Nginx Proxy Manager in `docs/operations/nginx-proxy-manager.md`.
- T4: move, rename and delete routes, listing bound. Svelte explorer with breadcrumbs, folder creation, uploads queued one after another with progress, cancel and replace, download links, rename, move and delete. Playwright tests of the explorer.
- T5: shares of a folder with users and groups, rights read, write and manage (ADR 0009). Every file route takes a `share` id resolved by the single access point. Shares follow their folder on move and delete. Directory search to find people. "Shared" screen and sharing panel. Playwright tests of sharing.
- T6: public links to a file or folder of the owner's home (ADR 0010): 256-bit token stored as a hash and shown once, mandatory expiry, optional password (Identity hasher, per-link unlock cookie) and download limit (no ranges), server-rendered pages without script, failures logged as `public-link-rejected` and counted by the address lock. Links follow moves and deletes. "Link" button, link panel and "Public links" list in the interface.
- T7: thumbnails with libvips (NetVips, loader allow-list, size and pixel limits, one at a time behind a `WorkGate`, WebP cache trimmed in the background) and PDF previews (PDF files checked by signature and shown inline, office documents converted by LibreOffice when `Tidhold:Previews:LibreOfficePath` is set, with a time limit and a private profile). The interface shows thumbnails and a Preview button and fits a phone screen (ADR 0011, `docs/operations/previews.md`). LibreOffice is not installed on the build machine: conversions are tested with a fake `soffice` script.
- T8: release archives `tidhold-<version>-<runtime>.tar.gz` with `SHA256SUMS.txt` (`scripts/Publish-Server.ps1`, `tools/Tidhold.Packaging`), `tidholdctl` with `update` (also the first installation), `rollback [--restore-database]`, `status` and `prune`, `current-release` and `previous-release` files instead of a link, health and smoke checks with automatic return to the previous release (ADR 0012). `deploy/install.sh`, systemd unit, administrator settings in `/etc/tidhold` named by `TIDHOLD_SETTINGS` and `TIDHOLDCTL_SETTINGS`. Guide `docs/operations/installation.md`. Tried in WSL Ubuntu with real archives (install, update, failed update with automatic return, rollback, prune), with a script in place of systemd. `deploy/install.sh` and the systemd unit are not yet tried as root. The trial found that the administrator's settings file was read before `appsettings.json`. Fixed with a test on the real web host builder. Security review: the database restore refuses links (root writing into the server's folder), service commands need a full path, a failed restore starts the server again, archive entries other than files and folders are refused, the example settings listen on 127.0.0.1 only.
- T9: moving a user's home to another storage location (ADR 0013): a `HomeMove` row run by a background worker that wakes only when a move is asked for, one at a time. The home is read-only (423) from the request to the end. Copy into `.moves/<id>` of the target with a SHA-256 read-back of each file, then copies of what changed up to `Tidhold:HomeMoves:MaximumPasses`. Links stop the move. The target must keep `Tidhold:Storage:MinimumFreeSpaceMegabytes` free. Switch by renaming then a transaction, old home kept in `.moved/<id>` until the administrator deletes it. Restart starts an interrupted copy again and finishes a move that had switched. Cancel before the switch. Security review: an upload authorised before the move could publish into the old folder after the copy (writes now hold a lease the move waits for), a user file named like a temporary copy could be overwritten (temporary files now live outside the copied tree), links were not checked on the home folder itself nor on the folders the move creates and deletes, and a database error during the switch left the home read-only until a restart. All fixed with tests. The interface had no storage screen until now: the new "Storage" tab of the administration lists, adds, makes default and removes locations, starts moves and follows their progress.
- T10: security test suite (ADR 0014, `docs/operations/security-tests.md`): `scripts/Test-Security.ps1` publishes the server, starts a throwaway instance on the loopback address, seeds it with `tools/Tidhold.SecurityScan` (administrator with an authenticator app, folder, file, share, public link), runs ZAP (API scan from the OpenAPI document, now published under `Tidhold:ApiDocument:Enabled`, plus baseline scans), Nuclei (no interaction server) and, with `-TlsHost`, testssl.sh in Docker, then evaluates the reports against `security/accepted-findings.json` (fails at `-FailOn`, default medium, NOT RUN when no report). First scans found two server errors (a passkey sign-in without its options, an overwrite of a file being read on Windows), missing `Permissions-Policy` and cross-origin headers, and API answers without `Cache-Control: no-store`. All fixed with tests. A second run found two more 500s from creation races (a folder created while a file takes its name, an upload replacing a file while a folder takes its name), now 409, and TLS 1.0 and 1.1 offered by the OS to Kestrel, now limited to 1.2 and 1.3 in the shipped settings. Security review of the suite: storage-location and home-move routes excluded from the active scan (they take any host folder and the instance runs as the developer), the caller's Tidhold, Kestrel and ASP.NET Core variables set aside during the run, session and storage bounds checked after the scans, INCOMPLETE verdict when a scanner writes no report, acceptances limitable to a location, `session.json` deleted, both new refusals logged. An architecture rule now rejects `a?.B.Should()` in tests: it had silently skipped 13 assertions, now real and passing. The session check then showed that ZAP's API scan ignored its exclusion list and renewed the scanner's security stamp (two-factor and passkey routes), so earlier runs had partly tested only the sign-in wall: the excluded routes now live in `security/excluded-routes.json` with their reasons and are removed from the API document ZAP imports. The check moved into the tool (`check` command, tested). Fifth run: no ZAP finding at Medium or above, no Nuclei finding, no server error. The four testssl.sh findings of `-TlsHost local` come from the development certificate and Schannel and are accepted for `host.docker.internal` only.
- Each lot went through an independent security review. Every HIGH and MEDIUM finding was fixed with a test, the rest is recorded in ADR 0006.
- Last `verify.ps1`: Quality Gate PASSED.

- T11: design pass (ADR 0015): graphite neutrals and one ink accent in `web/src/app.css` (light and dark), Lucide icons (`@lucide/svelte`) compiled in, a header with the current section marked, the file list in one card with tiles, photo thumbnails, the extension as a small label and icon actions (names kept in `aria-label`), an empty state, centred cards before sign-in, a quiet tab bar in the administration, and the public link page restyled to match. The greeting heading is gone: the E2E tests now check the account link in the banner, and the phone test names the elements that stick out (it caught a folder field pushing its button past a 375 px screen).

- Release v0.1.0 (2026-12-19): tag on `9d9d100`, GitHub Release published on the private repository `curvecoder/Tidhold` with the `linux-x64` and `linux-arm64` archives and `SHA256SUMS.txt`. Preparing it fixed the packaging script under Windows PowerShell and the checksum file (line feeds only, archives of the run only).

## 2026-12-20: first deployment and requests from use

- v0.2.0 runs on the maintainer's LXC behind Nginx Proxy Manager. TLS 96/100 by testssl, passive ZAP clean, CAA record set by the user.
- `robots.txt` and cache headers for the interface (`Tidhold:Interface:AssetCacheDuration`).
- Folder upload: a folder button and drops of folders on the files screen create the tree (`POST /api/files/folders` with `keepExisting`) then send the files. "Replace all" for names taken.
- The public link panel of an entry lists its links and revokes them. The panels are recreated for each entry (one showed the previous entry's link).
- Coloured tiles by file kind (`web/src/lib/kinds.ts`, `KindIcon.svelte`, colours in `app.css`).

## 2026-12-20: lot T13 hardening done

- Dependency check in `verify.ps1` now reads the JSON report of `dotnet list package --vulnerable` (the text match never
  fired under a French locale) and runs `npm audit`. Dependabot watches NuGet and npm. `SECURITY.md` in EN and FR.
- systemd unit: system calls filtered, outbound addresses denied except local networks, `AF_NETLINK` added (bubblewrap
  needs it: Office previews could not work under the v0.2.0 unit). `systemd-analyze security` 3.6 to 2.3 on a real
  systemd. `get-tidhold.sh` now installs the unit of each release on update, keeping the drop-ins.
- Thumbnails are made by the server program in `--make-thumbnail` mode, in a bubblewrap sandbox when available
  (ADR 0018). The adversarial review found that a process taken over inside a sandbox could leave a link to the database
  as its output, which the server then served (also true of the LibreOffice previews). Outputs are now treated as hostile.
  The attack was reproduced in the systemd container and is closed.
- Property tests on paths, passkey ids and blocked ranges (60 000 generated inputs): they found that a Windows server
  accepted device names such as `nul`, fixed.
- Operator guide `docs/operations/hardening.md`: administration on the LAN, container firewall egress, NPM, sandboxes,
  Proxmox Backup Server with an append-only user.
- Open choice: without bubblewrap (no `nesting=1`), the thumbnail process still runs apart but with the service's rights.

## Next

- T12 code is done: session keys in the data folder, signed releases (DER, key `deploy/release-signing.pub`, private key in `%USERPROFILE%\.tidhold`), `deploy/get-tidhold.sh` installs or updates in one command, AGPL-3.0 licence. `scripts/Test-Install.ps1` runs it in a throwaway Debian container. Left for T12: the checks on the real LXC behind Nginx Proxy Manager, with the user.
- Deployed front scanned on 2026-12-20: testssl 96/100, ZAP baseline and throttled ZAP API scan (0 failures, 120 passes, 1 informative warning on the content type of unknown addresses), Nuclei low and above (no finding). Next lot: T14 trash.
- Try `get-tidhold.sh`, an update and a rollback on the real Debian LXC (with systemd) before opening Tidhold to others.
- Not yet tested against a real fail2ban: run `fail2ban-regex` on the proxy machine at the first deployment.

## 2026-12-20: v0.3.0 released, v0.3.1 in progress

- v0.3.0 published and running on the user's server. The update first failed: `tidholdctl` probed `127.0.0.1` while the
  server listened on the LAN address, then refused to retry a release left by the failed update. Both fixed: the address
  comes from `Urls` in the server's settings file (`Tidhold:Releases:ServerSettingsFile`, `ServerAddress` only as fallback),
  and a release that is neither running nor the rollback target is replaced.
- Upload queue moved to the application (`web/src/lib/uploads.svelte.ts`, `UploadPanel.svelte`): it survives page changes,
  shows a summary instead of one row per file (only sending, failed and taken files are listed), offers Cancel all and
  Retry failed, waits for `Retry-After` on 429 instead of failing files, refreshes the listing once per batch, and warns
  before the tab is closed during uploads.
- Folder download as a streamed zip for owners, shares and public links (ADR 0008, `Tidhold:Files:HomeArchiveName`,
  `Tidhold:Files:ArchiveCompressionLevel`).
- Roadmap: T17 settings from the administration (per user where it applies), T18 languages (EN and FR first, one file per
  language), T19 folder download (done in 0.3.1), T20 chat, T21 WebDAV.
- Repository: `CLAUDE.md` no longer tracked. Rulesets protect `main` (no deletion, no force push) and `v*` tags.

## 2026-12-20: v0.4.0 released, lot T14 trash done

- v0.4.0 published and running on the user's server: `get-tidhold.sh` now runs the `tidholdctl` of the new release.
- Trash (ADR 0019): a delete renames the entry into `<location>/trash/<owner>/<item>` and records a `TrashItem` row, so
  nothing is copied and a failed rename deletes nothing. Entries deleted in a share go to the owner's trash. Shares and
  links of a deleted entry are removed and not restored. Restore numbers the name when it is taken and copies across
  locations after a home move. `TrashPurgeWorker` deletes expired entries every `PurgeInterval` and cleans leftovers at
  start. A location with trash entries cannot be removed. Settings `Tidhold:Trash:*`.
- Interface: Trash page (restore, delete for good, empty), the delete confirmation says where the entry goes.

## 2026-12-20: lot T15 account deletion and quotas done

- Account deletion (ADR 0020): `AccountDeletionService` blocks writes to the home (blocks are counted), records a
  `DeletedAccount` row and deletes the user in one transaction (shares, links, trash rows, group memberships cascade), then
  renames the home and the user's trash folder of each location into `<location>/deleted/<record>/home|trash`. Removing
  the entry finishes renames a stop left undone. Refused on the administrator's own account, during a home move, or when
  the home or part of the trash is on a location that cannot be reached. The administration lists deleted accounts and
  removes their files for good. A location that holds some cannot be removed.
- Quotas (ADR 0021): `Tidhold:Quotas:DefaultBytes` and a per-account `QuotaBytes` (null default, 0 no limit). Usage is
  the home plus the trash, cached per account for `UsageCacheDuration`, raised by uploads, dropped when trash entries are
  deleted for good. One measure per account at a time. Uploads reserve their length until they end and answer 507 over
  the limit, also while a body without length arrives. Uploads in a share count against the owner.
- Security review (opus): no critical or high finding. The 5 medium and 4 of the 5 low are fixed, the link swap by someone
  with disk access is accepted in ADR 0020. `GET /api/account/storage`, usage and limit in the administration list.
- Interface: Storage column, Storage limit and Delete account in the users panel, Deleted accounts panel, storage line
  on the account page. Detail columns fold under the name on phones.


## 2026-12-21: lots T15b secrets at rest and T16 operations done

- T15b (ADR 0022): authenticator keys and recovery codes are encrypted with Data Protection (`dp1:` prefix) by a user
  store subclass. Clear values from earlier versions are encrypted at start. Files are left to disk encryption, now
  described in section 7 of the hardening guide.
- T16 (ADR 0023): `OperationsMonitor` runs the health checks and an error count every `CheckInterval` and sends alerts by
  ntfy or e-mail (MailKit), each repeated at most every `RepeatInterval`. `storage-locations` health check, Degraded and
  outside readiness. `tidholdctl` writes `update-failure.json` beside the database on rollback. The server alerts and
  deletes it at start. Administration > Diagnostics tab, text report without secrets, test notification. Guide
  `docs/operations/notifications.md`, including the `IPAddressAllow=` override for public channels.
- Mandate of 2026-12-21: chain T16, T17, T18, T20, T21 without stopping. Local commits only, no push or release.
- T17 (ADR 0024): Administration > Settings lists every declared setting (reflection over the classes with a
  `SectionName`), with default, value and source. Values are stored in `ServerSettings` and applied by
  `StoredSettingsApplier` (post-configure), secrets encrypted with Data Protection. `SettingsCatalog` locks the sections
  and names that open the server or name paths and commands. Classes marked `[AppliesAtOnce]` follow the monitor. Others
  wait for **Restart the server** (exit code `Settings:RestartExitCode`). `Settings:IgnoreStored` sets stored values
  aside. The rate limiter now runs after authentication and counts signed-in requests per account, with an optional
  own limit per user (`TidholdUser.RequestLimit`).
- T18 (ADR 0025): `web/src/locales/<tag>.json` per language (en, fr, about 465 keys), `t()` and `tn()` in
  `lib/i18n.svelte.ts`, plurals by `Intl.PluralRules`. The account's choice (`TidholdUser.Language`, `PUT
  /api/account/language`), else the browser's, else English. The parity test fails on a missing key, an empty text,
  different placeholders or a key the interface asks for that no file has. E2E contexts run in `en-US`
  (`fixture.NewContextAsync`). Server messages stay in English. Guide `docs/translating.md`.
- T20 (ADR 0026): chat module under `/api/chat`, mapped only when `Tidhold:Chat:Enabled` (the sign-in state lists
  `modules`). Conversations with members. A two-person conversation is unique (`DirectKey`). Groups add their active
  members at creation and only for their members. New messages go to the pages through server-sent events
  (`/api/chat/events`, `ChatEvents` in memory, one bounded channel per open page, keep-alive and lifetime settings,
  `X-Accel-Buffering: no`). Messages of a deleted account stay without author. Interface: `Chat` store kept by the
  app (unread badge in the menu), `ChatScreen` at `#/chat` and `#/chat/{id}`, E2E with two browsers.
- T21 (ADR 0027): WebDAV on `/dav/` over the home of the account, mapped only when `Tidhold:Dav:Enabled`. Sign-in by
  HTTP Basic with an app password (`AppPasswordAuthenticationHandler`, scheme `AppPassword`). `UseTidholdDavSignIn`
  replaces the principal of every `/dav` request, so a session cookie never opens it, and an app password opens nothing
  else. App passwords: 160 random bits shown once, stored as SHA-256, made on the Account page with the current password
  (and a two-factor session when the account has factors), cascade-deleted with the account. Wrong ones count against
  the address and log `app-password-failed`. Every method reuses the interface's file code (quota, upload slots,
  trash). COPY stages in `.uploads`, whose partial folders are cleaned at start. Locks are handed out, not enforced.

## 2026-12-21: v0.5.0 prepared, lots T22 to T25 done

- v0.5.0 (T14 to T21) is tagged locally on `440fce0` with archives in `<ARTIFACTS_ROOT>/Tidhold/release-v0.5.0`. Not
  pushed at the maintainer's request. The tag and archives predate T22 to T25: move the tag and rebuild before release.
- Mandate of 2026-12-21: add T22 to T25 to the roadmap and chain them. Local commits only.
- T22 (ADR 0028): versions of a file kept on overwrite, listed, restored and deleted from the file panel, counted in the
  quota, pruned by number and age.
- T23 (ADR 0029): `/dav-shares/` serves the folders shared with the account, named "folder (owner)" with an id suffix
  on a clash. `FileLockStore` enforces WebDAV locks on every write (423), from WebDAV and the interface alike. A lock
  below a folder only blocks deleting, moving or overwriting the folder. The owner may break any lock in their home.
  Lowering or taking back a grant, or deleting a share, drops the other accounts' locks.
- T24 (ADR 0030): `GET /api/files/search?q=` walks the home and incoming shares by name (no links followed), bounded by
  `Search:MaximumScannedEntries` and `Search:MaximumResults`. Search field in the header, `#/search/<text>`.
- T25 (ADR 0031): the server reads `web/src/locales/*.json` (copied to `locales/` next to it). `server.*` keys hold the
  English texts as templates. Problem details are translated by `CustomizeProblemDetails` from `Accept-Language`,
  which the interface sends with the account's language. Alerts use `Notifications:Language`.
  `ServerTextsRulesTests` fails when an error text of the server has no English template (it caught T24's texts).

## 2026-12-21: v0.6.0 released, lots T26 to T30 done

- v0.6.0 (T14 to T25) published on GitHub. The v0.5.0 tag is pushed without a Release. Since then, local commits only.
- Mandate of 2026-12-21: add T26 to T29 to the roadmap and chain them. Then the maintainer asked for the users panel,
  the semicolon rule and T30.
- T26 (ADR 0032): drop links and public link pages in the visitor's language.
- T27 (ADR 0033): gallery view, full-screen viewer, media played inline, also through public links without a download
  limit. Failed thumbnails are not made again.
- T28 (ADR 0034): activity feed and digests by e-mail (address confirmed by a code) or ntfy (topic of at least 20
  characters on the administrator's server). Daily caps, give-up after repeated failures, every limit a setting.
- Users panel: the administration users table opens a details panel. Confirmations use `ConfirmDialog` in the users,
  groups, blocked networks and deleted accounts screens. About a dozen other screens still call `confirm()`.
- Prose rule: no semicolon joins two sentences in any text. `ProseRulesTests` enforces it.
- T29 (ADR 0035): manifest, icons and a service worker that keeps only the application shell from a fixed list. Photo
  picker on touch screens. Guide `docs/guides/photo-backup.md`. Not tried on a real phone.
- T30: user guide, 22 screen pages and architecture, in English and French, index `docs/README.md`. Screenshots come
  from `DocumentationScreenshotTests` (trait `Category=Documentation`, kept out of `verify.ps1`), run with
  `dotnet test --project tests/Tidhold.Tests.E2E --filter-class Tidhold.Tests.E2E.DocumentationScreenshotTests`.
  `DocumentationLinksTests` checks relative links in the docs.
- Known: in French at 1280 px the administration header wraps the account name to a second line.
- Next: release v0.7.0 when the maintainer asks.

## 2026-12-22: v0.7.0 released, lots T31 to T41 done

- v0.7.0 (T26 to T30) published on GitHub. Since then, local commits only. The maintainer's server runs 0.7.0.
- T31 to T37: chat rules, settings in the interface with descriptions, last administrator kept, allowed networks and
  automatic bans, emergency lockdown and `tidholdctl recover-admin`, API tokens, `/api/v1` with an OpenAPI contract,
  status for Home Assistant, webhooks and service accounts. T37b: password hashing kept off the request threads.
  T37c: load tests by configuration, results in `docs/operations/capacity.md`.
- Sign-in overload answered quickly (`7d0797c`). Sign-ins measured again on 2 and 4 processors after the fix.
- T38: French documentation rewritten in natural French. The native-writing rule is now in the documentation-writer
  skill.
- T39 (ADR 0044): entity tags and conditional writes on WebDAV, folder-limited app passwords, text and Markdown editor,
  KeePass and Office guides. `scripts/Test-WebDavClient.ps1` runs rclone as a real client (46 checks, outside
  `verify.ps1`). rclone sends no `If-Match` on its own.
- T40 (ADR 0045): CalDAV and CardDAV, sharing with accounts and groups, app passwords scoped to files or to calendars.
  The security review found a stack overflow from deeply nested XML (one request could stop the server), fixed with a
  depth limit, plus sync paging, quota accounting, batched multigets, date range checks and an atomic collection limit.
  No real calendar client was tried: integration tests replay their requests.
- T41 (ADR 0046): side bar layout chosen by the maintainer among three mock-ups, account menu, New menu, coloured SVG
  icons, drawer on phones. Sizes use the units of the reader's language (Ko, Mo, Go in French).
- Not checked: the installable app and calendars on a real phone, a real `recover-admin` request file under systemd.
- Next: propose v0.8.0 and wait for the maintainer before pushing or publishing.

## 2026-12-22: v0.8.0 released, lots T42 to T46 done

- v0.8.0 published (tag on `a1a1e0c`). The update test from 0.7.0 under systemd found that `tidholdctl` was not on the
  PATH: install and update now link `/usr/local/bin/tidholdctl`. A real `recover-admin` worked in that test.
- T42 (`d495271`): every confirmation uses the app's dialog, a folder picker for moves, hidden conversations and left
  groups listed and shown again, "New text file", ten screens loaded on demand (main chunk 145 to 110 kB gzip),
  aligned calendars rows, storage table and French administration header. The New menu E2E test
  `NewMenu_WhenUploadFilesIsChosen_OpensTheFilePickerAndSendsTheFiles` failed once in a full run (file chooser not
  opened) and passed in every rerun: watch it.
- T43 (`ffef847`, ADR 0047): Public links page, extend and delete. The address is still shown only at creation, a
  decision the maintainer confirmed (only a hash of the token is stored).
- T44 (`a59791f`, ADR 0048): deleted calendars and address books go to the trash. Plain HTTP outside a declared proxy
  answers 400 with a translated page.
- T45 (`0f26125`, ADR 0049): vCard 4.0 accepted, import of `.ics` and `.vcf` files.
- T46 (`17bbef3`): expired links removed in the background after `ExpiredLinkRetention` (30 days), and a contact
  without UID gets one derived from its content, so a second import reports it unchanged.
- Not verified on real devices: calendars and contacts clients, the installable app, a Google export imported by hand.
- Next: release v0.9.0 when the maintainer asks.

## 2026-12-23: v0.9.0 and v0.10.0 released, lots T47 to T51 done

- v0.9.0, then v0.10.0 built without paths of the build machine (`ea32345`). v0.10.0 is the only release left on GitHub.
- T47 (`d4b965c`, ADR 0050): `tidholdctl backup` and `restore`, hard-linked copies, check of each copy, systemd timer.
- T47b (`9b72683`, ADR 0051): `get-tidhold.sh` probes bubblewrap under the service restrictions and relaxes only what it
  needs in `sandbox.conf`. Running the script again repairs the sandbox. Failed previews are reported as failures.
  Not verified under systemd: the test container has none.
- T48 (`74a6c33`, ADR 0052): `tidholdctl import-nextcloud` over the network, one account at a time. Tested against a
  fake Nextcloud only.
- T51 (ADR 0053): `scripts/Test-Fuzz.ps1` runs SharpFuzz and AFL++ in Docker on 13 parser targets, and
  `tests/Tidhold.Fuzz.Tests` replays seeds and findings in each build. Schemathesis runs in `Test-Security.ps1`.
  Found: a backup manifest without `check` crashed `tidholdctl backup list`, an empty passkey credential answered 500,
  invalid bytes in an XML declaration made .NET's reader throw `ArgumentOutOfRangeException` (500 on WebDAV and CalDAV,
  a crash of the Nextcloud import), and the restart route stopped the scanned instance (now excluded). Below the threshold, Schemathesis reports that the
  API document lists only the success answers of most routes and none of their validation rules (ST103, ST202).
- T50: preparation of 1.0 (ADR 0054). `compatibility/migrations.txt` (each migration with a SHA-256 of its code) and
  `compatibility/settings.txt` (every setting name) are checked by `CompatibilityRulesTests`: a new migration or setting
  adds a line, a recorded one never changes. The API documents describe the problem answers of each route
  (`ProblemResponses` operation transformer), and `docs/api/openapi-v1.json` was written again, additions only. The file
  picker E2E waits go through `FileChooserWait`, which removes the race of `RunAndWaitForFileChooserAsync` (not
  reproduced in 12 runs, fixed from the cause). `Test-Security.ps1` runs its containers through `Invoke-Docker`, since
  ZAP's stderr stopped the script under Windows PowerShell 5.1. The whole documentation was read again in both languages.
- Next: T49 (Web Push).

## 2026-12-24: lots T49 and T52 done

- T49 (`a0048e5`, ADR 0055): Web Push, encrypted and signed by Tidhold, one subscription per device, forgotten at sign-out.
- Long AFL++ campaign: 2 hours on each of the 13 targets of T51, no crash and no hang. `Test-Fuzz.ps1 -Parallel` runs
  several targets at once, each with its own harness folder.
- T52: seven more AFL++ targets (`dav-credentials`, `dav-destination`, `dav-if`, `language`, `admin-values`,
  `nextcloud-address`, `release-archive`) and a WebDAV, CalDAV and CardDAV protocol fuzzer in
  `tools/Tidhold.SecurityScan` (`dav-fuzz`, step 7 of `Test-Security.ps1`). Found and fixed:
  - `push-device`: a host with characters IDN refuses made `Uri.IdnHost` throw (500 on device registration). Push
    addresses must now be ASCII.
  - `release-archive`: damaged tar headers (`OverflowException`, `NotSupportedException` for sparse entries) and a
    `release.json` in invalid UTF-8 crashed `tidholdctl update`. Entries writable by group or others, or unreadable by
    their owner, are now refused as well.
  - The protocol fuzzer: a body over the size limit was logged as a server error with its stack. Client faults
    (`BadHttpRequestException`) no longer are (`RequestExceptionPolicy`).
- ADR 0056: running the server tests as in production (invariant globalization) showed that names were never composed
  to NFC in production. The server and tidholdctl now ship ICU (`Microsoft.ICU.ICU4C.Runtime`, about 2.4 MB more memory
  at rest) and the server composes once, at its first start, the names an earlier version stored decomposed
  (`ComposedNamesUpgrade`, marker `.names-composed` in the data folder). Checked in a Debian container without ICU.
- Not pushed: T47b, T48, T51, T50, T49 and T52 are local commits.

## 2026-12-24: lot T53 done

- Authorization matrix (`tests/Tidhold.Server.Tests/Authorization`, ADR 0057): every route called with another account's
  identifiers and paths, as another account, with an API token, as a share reader and without a session. Token rights
  and WebDAV, CalDAV and CardDAV access are checked the same way. Proven by four injected faults.
- Adversarial review by five independent reviewers, thirteen flaws fixed, each with a test that failed first:
  - accounts: a password change and a disabled account left app passwords and tokens working, "sign out everywhere"
    waited for the next session check, the sign-in lock depended on how the name was written, a passkey registration
    without options answered 500;
  - files and links: a drop without length, a drop during a home move, a full password tracker that stopped counting, a
    WebDAV copy race over the quota, a restored folder reopened to a stale share, a case-only rename that dropped a share;
  - tidholdctl and the install script: a link planted during a rollback, the setup code read as root.
- Static analysis (`scripts/Test-StaticAnalysis.ps1`): CodeQL security-extended finds nothing on C# and TypeScript, the
  six Semgrep results are false positives listed in `security/accepted-sast.json`. CodeQL does not read Svelte, so
  `InterfaceRawHtmlTests` forbids raw HTML in the interface.
- Accepted, not fixed: version keeping releases its quota reservation before counting (bounded by upload slots), and the
  other low findings listed with their reason in the T53 working notes.
- Stryker must run from `tests/Tidhold.Server.Tests` (from the root it runs the E2E tests too and stops).
- Not pushed: T47b, T48, T51, T50, T49, T52 and T53 are local commits.


## 2026-12-24: v0.11.0 prepared, not pushed

- French documentation read again as native French (`a2f6154`): 36 pages, facts, links, headings and code unchanged.
- GitHub: private vulnerability reporting turned on. The orphan `SHA256SUMS.txt` of the SocketForge v2.0.0 release was
  removed. The Forge repositories ignore `.codegraph/` and `nupkg/` (local commits). The stored NuGet token answers 401
  and must be renewed by the maintainer.
- v0.11.0 tagged locally on `a2f6154`. Signed archives in `<ARTIFACTS_ROOT>\Tidhold\dist-0.11.0`, with the release notes.
  Fresh install test passed. Update test from 0.10.0 under systemd passed: release switch, health, recover-admin,
  security exposure 2.3. Name composition at first start is covered by the automated tests only.
- `Test-Install.ps1` now judges Docker by its exit code (Windows PowerShell 5.1 made stderr fatal).
- Not pushed: T47b to T53, the French documentation and the v0.11.0 tag.

## 2026-12-25: v0.11.0 published, checks after the release

- v0.11.0 published. The maintainer's server runs it.
- Update from 0.9.0 straight to 0.11.0 under systemd passed. A file uploaded with a decomposed name (macOS) on 0.9.0 is
  renamed on disk at the first start of 0.11.0 and opens by both forms of its name.
- Security scans of 0.11.0 on a local instance (ZAP, Nuclei, Schemathesis, 35,842 WebDAV requests): nothing at or above
  Medium, no server error. testssl.sh was not run.
- Schemathesis found that API errors without a body broke the documented `application/problem+json`. `ProblemBodies`
  now gives them one, with translated titles since the interface shows them.
- The example network of the docs, tests and screenshots is now `192.168.1.0/24`.

## 2026-12-26: documents on phones (after v0.11.0)

- Reported by the maintainer on 0.11.0: on a phone, the preview of a `.docx` or a `.pdf` answers 401.
- Phones and installed apps now show documents inside Tidhold with PDF.js (ADR 0058). Checked on an emulated Android 15 with
  Chrome 124, in the browser and as an installed app. The 401 itself was not reproduced there: 0.11.0 downloads the file.
- That check showed that Back left the installed app while a document or a photo was open. Back now closes the viewer.
- v0.11.1 released on 2026-12-26 (tag on `10c4b62`). Fresh install, update from 0.11.0 and rollback tested in containers.
  The security scans ran on it before publication: one Medium finding of Schemathesis (ST301), a false positive now accepted
  for its route only.

## 2026-12-26: app passwords pick their folder (after v0.11.1)

- Asked by the maintainer: the folder of an app password is picked in a window, no longer typed. A file can be picked too,
  which limits the password to its folder and shows the address to give to KeePass (ADR 0044).
- The save sequence of KeePass (write beside, delete, rename) is covered by a server test. KeePass itself was not run.

## 2026-12-26: lot T57 done

- `src/Tidhold.Sync.Desktop`: Avalonia application with the look of the web interface. Sign-in, synchronisation with progress, files to check, settings, icon near the clock, single instance, start with the session.
- Engine: progress and speed (`SyncMeter`), last changes, folders left out, end of a conflict, working folder that can be moved (`StateFolder`).
- Server: `/dav-sync/space` tells which files an app password opens. A new password of another folder is refused.
- An independent review found 5 serious and 8 medium defects, all fixed. The serious ones, except the exceptions that ended the application, have a test that failed first. The state of a link is now deleted file by file, never as a whole folder.
- Tried on Windows against a disposable server: 32 files sent with progress, second start, close button, end of the Windows session.
- Not tried: the previewer of Visual Studio, the menu of the icon near the clock with a mouse, the window on Linux (the engine tests pass there).
- Known limits: on Linux, leaving out `Photos` also leaves out a folder named `photos`.

## 2026-12-26: lot T58 done, Tidhold Sync on trial

- `scripts/Publish-Sync.ps1`: installer for Windows, AppImage for Linux, archives of the program without a window, in the signed list of the release. Run it after `Publish-Server.ps1`, with the same folder.
- Updates checked against the release key before anything is installed (ADR 0060). A trial of the updates needs keys of its own.
- Tried for real with a trial key: installation, update by the button and uninstallation on Windows 11, update by the button in a Debian 13 container.
- Found by the trials and fixed: empty texts without a system language, French shown to other languages, buttons without a name for screen readers, packages kept in a shared folder on Linux.
- An independent security review found no way to pass a forged update. Its nine findings are fixed.
- Guide `docs/guides/tidhold-sync.md` in both languages. The home page is rewritten in both languages.
- Not tried: a Linux desktop with an icon near the clock, FUSE present, the arm64 archive, Windows on another computer.

## 2026-12-26: French documentation written again

- Every French page is written from what the reader wants to know, no longer from the English sentences. The maintainer approved the tone on the home page.
- New page `docs/operations/security-results.md`, and a section of the index for the measurements of performance and security.
- Facts corrected in both languages on the way: settings file of ntfy, outbound connections, sign-ins per second, pipeline and background services of the architecture page.

## 2026-12-26: what the scans of 0.12.0 found

- ZAP got one internal error from `POST /api/files/move`: a share made between the move on the disk and the one in the database. The first share stayed on the free path, for the next folder of that name to inherit. Present since the shares exist.
- Changes of one home now run one at a time (`HomePathFollower.HoldAsync`): moves, deletions, new folders, restores from the trash, WebDAV copies, new shares, links and app passwords. Order: the gate of the file, then the one of the home. Never the other way round.
- An independent review of that fix found more: a row deleted meanwhile undid the changes of all the others (`SaveIgnoringGoneRowsAsync`), and a WebDAV copy forgot the shares and versions of an entry made while it was staged.
- The WebDAV fuzzer now covers the routes of `/dav-sync`, except the event stream. An internal error reported by ZAP counts as high, no longer low.
- Dependabot waits seven days before it offers a new version. Security updates do not wait.
- Final scans of the corrected code: nothing at medium or above left open. Nuclei once ended without testing anything and still counted as run: an empty `nuclei.jsonl` must fail the scan (to do).

## 2026-12-27: several folders in Tidhold Sync (T59)

- One independent link per folder (ADR 0061). `FolderServer` shows the engine one folder of Tidhold as the top. Page **Folders** in the application, commands `add`, `list`, `change`, `remove`, `leave-out` and `take-back`.
- An independent review found six serious defects before the commit. Ten cases were reproduced by a failing test first. The agreement on a left-out path is now forgotten when the choice is saved, which 0.12.0 does only at the next round.
- `FolderPair.Excluded` is null to keep the choices of the link, and a list to replace them.
- Known limit: a linked folder renamed in Tidhold is downloaded by the main link under its new name.
- The scan now fails on an empty Nuclei report. The install script fix `9cbff30` ships with it.

## 2026-12-27: lot T60, Tidhold Sync under load (ADR 0062)

- Found by the maintainer's trial of 0.12.0 on 180 000 build files: 429 on every kind of request of the account, a window that did not answer any more, files locked while they were sent.
- Server: `Tidhold:RateLimiting:SyncPermitLimit` (3000), counted per account apart from the browser. A page explains a 429 to a browser.
- Client: `HttpSyncServer.SendAsync` waits for `Retry-After` and makes the same request again. `SyncMeter.WaitsUntil` tells the window and the command line.
- Window: a change is no longer posted to it one by one. It reads the last changes with its timer (`RefreshInterval`) and adds only the new rows.
- A trial with 40 000 files in a container showed three silent minutes after a round: each line of the journal read the whole state of the client. The paths below a folder are now asked by range (`SyncDatabase.Below`).
- Trials before 0.13.0, server and client in one container: 12 000 files at the shipped limit, 40 000 files while a program kept changing them, 120 000 files at rest (44 minutes for the first round, 3 seconds for the next ones). Both sides were the same at the end, and a browser session was never refused.
- The real window, asked ten times a second whether it answers while thousands of files go: 50 ms at worst, against 42 seconds out of 45 without an answer for 0.12.0.
- The list of recent changes can be hidden (`ShowRecentChanges`). Hidden, it is not read at all.
- Files are sent with `FileShare.ReadWrite`, after a check that no program has them open to write.
- Scans of 0.13.0: nothing at medium or above. Nuclei gave the server up after 30 timeouts, at 51%, and ended well with an empty report. `-nmhe` stops that, and its messages stay visible. The server answered `/health/ready` within 0.1 s all along.
- WebDAV fuzzer: a null character in the path is refused before the body is read, and the client may see a closed connection. This is no longer counted as a hang.
- Tag `v0.13.0` is local, on `3cb8f63`. Archives tested: fresh install, update from 0.12.0, real synchronisation with several folders, rollback. Not run: the Windows installer.
- `v0.13.0` published on 2026-12-27. The twelve files were downloaded without signing in: checksums and signature are good.

## 2026-12-27: lot T61, choices in Tidhold Sync (ADR 0063)

- Pending deletions have three answers: delete too, put back, keep without synchronising. The page names the folders and the side that lost them.
- The main folder may go with one folder of Tidhold. A linked folder may be inside another one. The editor lists the files of the computer too, so a private one is left out before the first round.
- An independent review found six defects before the commit, all reproduced by a failing test first. The worst sent an old copy of a file that another link follows, after the main folder went with another folder.
- `FolderPair.Excluded` and `TakenBack` are now differences from the choices the link has. This replaces the whole list of T59.
- One logo, the folder with a T, in `web/src/lib/icons.ts`. `favicon.svg` is checked against it, and `scripts/Render-AppIcons.ps1` draws the PNG files and `app.ico`.
- Known: the interface and WebDAV show the date the server received a file, not its original date, which is kept in the database.
- Any folder but the last can be removed, the first one too. Its profile stays without a folder (`SyncProfile.HasFolder`) and keeps the account.
- Idea for later, set aside by the maintainer: show the original date of files in the interface and give it over WebDAV.
- Before 0.14.0, the real window was used with clicks against a local server: 700 files deleted in Tidhold were put back, the first folder was removed while the other one went on, and a folder was added with a subfolder left out, which was never sent.
- Tag `v0.14.0` is local. Archives tested: fresh install, update from 0.13.0 under systemd, `--put-back` of 700 files and removal of the first folder through a proxy, rollback. Scans, CodeQL and Semgrep: nothing new. Not run: the Windows installer. The server differs from 0.13.0 by its logo only.
- `v0.14.0` published on 2026-12-27. The twelve files were downloaded without signing in: checksums and signature are good.

## After 0.14.0 (2026-12-27)

- T62: `tidholdctl update` alone runs the `get-tidhold.sh` of the installed release, which hands over to the one of the new release once it is checked (ADR 0064). An older "latest" is refused before any change (`can-update-to`, asked by the script). Tested in a container by `scripts/Test-Install.ps1`.
- T63: in Tidhold Sync, a change of a folder closes only the links whose left-out paths change. `ProfileLinker` asks for it through its `release` callback. Profiles are read and written one at a time. A main folder that follows everything always restarts when a folder is added.
- T63: the first page has a line for each folder that moves files, and the Folders page shows the state and the progress of each one (`FolderActivity`).
- T64: `web/src/lib/deletions.svelte.ts` keeps the running deletions for the page, not for a screen, and is reset at sign-out. An independent review found that a refusal was lost when the user had changed screen, and that the focus was lost.
- T65: the slow comparison without accents runs only when the text or the name is not plain ASCII.
- T66 and T67 come from a review by Antigravity, checked against the code. Set aside, being recorded choices: no index for the search, no expansion of repeated events on the server, one process.
- T67: the workflow was never run. The browser tests on Ubuntu are the unknown part (certificate trusted by Chromium).
- Installer: `get-tidhold.sh` waits for a running `apt` (`TIDHOLD_APT_WAIT`, 300 seconds). `scripts/install-test/office-previews.sh` makes previews of real documents with the real LibreOffice, inside the service, in a container of the kind Proxmox makes. Run it before each release.
- T68: a calendar import is read piece by piece, with a limit on the text it produces (`Tidhold:Calendars:MaximumImportTextBytes`).
- T69 and T70: the findings of the second Antigravity review. The confirmed ones were corrected, most of them after a test that failed first.
- No failing test was seen first for: the wait after a stopped helper program, two restores of one entry at once, two entries added to the block list at once, a file deleted while a folder is measured (Linux only), the named pipe given as a release (Linux only), the change journal of an empty account, the listing of changes in one query, the quota of a WebDAV copy.
- Two independent reviews of these lots found 16 defects, corrected after a test that failed first, except the quota of a deleted event, the order of the counts of a drop, the empty file held open and the leftover of an interrupted restore. The serious ones: ending a conflict on a shortened name could take the copy itself or another file for the original, an ended session closed the editor with its unsaved text, and the first reading of a calendar restored from the trash never ended. A blank recovery code was reported as a way in: Identity refuses it, and only the server error it caused was corrected.
- Known and left: the storage used is not raised by an upload that ends while the home is measured for the first time. The next measure, after `Tidhold:Quotas:UsageCacheDuration`, counts it.
- Set aside from this review, with the reason: a calendar listing reads the objects even when only their tags are asked (bounded by the limit per calendar). A Nextcloud import tried twice leaves the account without its invitation (the administration makes a new link). A request that revokes sessions is seen by an open stream at the next check (ADR 0006). Clipboard over plain HTTP (refused by the server anyway). One language file per language in the interface. Keyboard arrows between the administration tabs. Versions of the LibreOffice wrappers, group rights of the data folder and the 0644 request file of the update timer. Equal size and date taken for an unchanged file by backups (ADR 0050).

## 2026-12-27: lot T71 done

- A single file can be shared with an account or a group (ADR 0066, migration `SingleFileShares`). The access point refuses every other path of such a share, and its top unless the caller asks for it by name.
- An independent security review found no way to see the files around the shared one. It found eight defects, corrected: an upload or a restore that ended after the file had been moved, replaced or taken back still wrote (this one also concerned shares of a folder), a new kind of activity entry that would have broken the feed after a rollback, and locks of the folder shown to the guest. Six of them were first seen failing in a test.
- Without a failing test first: a file that vanishes while it is listed, the locks left by a share that goes away, and the order of a drop link. They need two requests within a few milliseconds.
- Known limits, in the ADR and the guide: a program that saves by replacing the file ends the share of its owner.

## 2026-12-27: lot T72 done

- Tidhold Sync follows a folder or a file shared by someone else (ADR 0067). A link keeps the id of the share, so a folder renamed by its owner stays linked.
- The reading routes are `/dav-sync/shares` and `/dav-sync/shares/<id>/…`. Writing goes through `/dav-shares/<id>/`. An app password limited to a folder sees none of them.
- A read-only share only receives. What was changed on the computer stays there and is listed under "To check". A share taken back stops its link and keeps the copy.
- An independent review found no way for a share taken back or renamed to delete or overwrite anything. It found five defects, corrected after a test that failed first: a conflict on a file shared alone stopped its link, files deleted while a share was read-only were deleted for the owner once writing was allowed, a change of case blocked updates on Windows, the password could not be changed when the first share was gone, and an older version would have taken a share for the user's own files.
- Known: a large file sent to a share starts again after a cut, because unfinished uploads count against the owner.
- Names that differ only by case, files and whole folders, are tested on a Windows disk, and the guide has a section about Linux and Windows.

## 2026-12-28: lot T73 done

- First complete blind review before a release: six reviewers without knowledge of the project read the files, accounts, calendars and chat, interface, installation and synchronisation code. Each finding was checked in the code, then in a test that failed first where one could be written. The decisions are in ADR 0068.
- Corrected on the server: a crash during a replace, durations that stopped the server, the restart button, alerts by e-mail that stopped it, listings cut in silence (507 now), calendars replaced by the import of one occurrence, revoked app passwords that blocked an address, notifications lost while a tab was hidden, the password asked again before giving administrator rights.
- Corrected in `tidholdctl`: restores and updates left half done, a file gone during a backup that discarded the whole copy, damaged files shared again, an unplugged backup disk nobody was told of (run `tidholdctl backup --enable` again), rights too strict under a root umask of 027.
- Corrected in Tidhold Sync: renames made on the site taken for deletions, first synchronisation of identical disks, whole disks, exFAT disks, the password kept in a file once a keyring answers, a folder that comes back, an application that stopped unseen. `tidhold-sync password` is new.
- Corrected in the interface: a question answered for another conversation, messages missed after a refused stream, a failed folder upload that could not be tried again, settings typed and lost, thumbnails refused for a moment, slow folders of thousands of files.
- The corrections were then reviewed by two other readers. They found that a folder named "Recovery" at the top of a link was no longer synchronised, that a backup could pass although its source disk went away, and that the history showed old deletions as renames. These and nine smaller defects were corrected, each after a test that failed first where one could be written.
- Not reproduced: a passkey without verification of the person, thumbnails without a sandbox.
- Set aside: an account locked by someone else's attempts keeps its passkeys as a way in. Versions go with a deleted file (ADR 0028). A WebDAV move over a file sends the replaced one to the trash with its shares (ADR 0066). A moved data folder must be told to `tidholdctl`. A drop link holds the announced length during the upload. Two Nextcloud calendars of the same name are merged by the import. An imported calendar whose lines are folded inside a character is refused as not being UTF-8. Upload slots refused without a waiting time need a click on retry. Without a keyring, the desktop application does not say that the password is in a file only the user can open.

## 2026-12-28: lot T74 done

- "To check": an answer about deletions keeps its row until the round that took it is over. The buttons give way to a line and a bar: answer saved, other files first, number of deletions made. `SyncStatus.Answered` tells which round took the answer, `ISyncLink.Answering` keeps it for the window.
- The row stays the same object while each round finds the same deletions, so that a click is not lost under the pointer.
- Files left alone: a link, a refused name and a file larger than the server allows have a reason of their own. A refused folder is named once, not each file below it.
- An answer about deletions survives a lost connection. A round that did not compare everything keeps the files to check of the last one that did: restarting the server emptied the page before.
- The first `verify` run on GitHub failed on one browser test, whose Playwright requests do not trust the development certificate on Linux. The browser reads the manifest itself now. To confirm at the next push.

## 2026-12-28: lot T75 done

- Exclusion filters per link, for files or for folders (ADR 0069): engine, window and command (`--files-like`, `--folders-like`).
- The content of a link is shown without an inner limit of height. The page scrolls, and its buttons stay in sight. The folders of Tidhold are folded once a link has one.
- Once more is left out, the window offers to put the copies of Tidhold in its trash (`--trash-in-tidhold` for the command).
- What is left out no longer starts a round.

## 0.15.0 (2026-12-28)

- Two independent reviews of T75. The second one blocked: a left-out folder went to the trash with whatever it held at that moment, and a filter could lose a renamed folder. Both were corrected before the first commit.
- Tests on Windows and Linux. The Linux build refused a member order that the incremental Windows build had let through.
- The release check now looks for the output folder too. It stopped the build twice: this note named it, and Avalonia wrote the path of the debug file in the application, which is now released without one.
- Archives tested: fresh install, update from 0.14.0 and rollback in Docker and in a Proxmox container, Office previews with the real LibreOffice, the Restart button with a second factor, a real synchronisation with filters. Not run: the Windows installer.
- Scans, CodeQL and Semgrep: nothing new.
- `v0.15.0` published on 2026-12-28. The twelve files were downloaded without signing in: checksums and signature are good.

## 2026-12-28: lots T76 and T77 done

- Tidhold Sync: the files left alone are in a tree with check boxes (ADR 0070). Exclude makes filters after a confirmation, Ignore keeps the path and the reason in the link until a round no longer reports the file, and each line opens its folder.
- The independent review found three serious defects before the commit: a folder replaced by a link was excluded as a file, a refused folder name came back at each round, and excluding one of two names that differ by case left out both. Fixed with tests.
- `tidholdctl backup --disable` ends the backup alert. The status keeps since when, so a later copy that fails still alerts (ADR 0050).
- `get-tidhold.sh` restarts the server once, and not at all when an update changes no drop-in (ADR 0051). `Test-Install.ps1` counts the restarts: to run on the archives of the next release.

## 0.16.0 (2026-12-28)

- Tests on Windows and Linux. The Linux run found that a second start of Tidhold Sync right after another one could leave the window closed. Corrected before the tag.
- Archives tested: fresh install, update from 0.15.0 and rollback in Docker and in a Proxmox container, one start of the server per update, the backup alert before and after `tidholdctl backup --disable`, Office previews with the real LibreOffice, the Restart button with a second factor, a real synchronisation with filters. Not run: the Windows installer.
- Scans, CodeQL and Semgrep: nothing new of medium severity or above. The complete blind review was not repeated: 0.15.0 had it, and the changes since then had their own independent review.

## 2026-12-28: lots T78 to T80 done, blind review of the synchronisation engine

- T78 (ADR 0071): lighter search for changes. T79 (ADR 0072): people chosen from a list. T80 (ADR 0019): filter of the trash.
- Blind review before 0.17.0, limited to `src/Tidhold.Sync` and to the loss of data. One serious defect, reproduced and fixed: a disk that went away during a round (ADR 0071).
- Known and left as it is: a file edited without a change of size or date is not seen (in the guide). A file renamed to an ignored name, or renamed and edited but refused by the server, leaves the server for its trash while the computer keeps it. Agreements outlive a change of `IgnoredNames`. Two folders that differ only by case are left out together on Linux.

## 0.17.0 (2026-12-28)

- Tests on Windows and Linux, the correction of the lost disk included.
- Archives tested: fresh install, update from 0.16.0 and rollback in Docker and in a Proxmox container, one start of the server per update, Office previews with the real LibreOffice, the Restart button with a second factor, a real synchronisation through an HTTPS proxy. Not run: the Windows installer.
- Scans: one alert of ZAP, a random identifier taken for a card number, accepted for its route only. CodeQL and Semgrep: no open result.
- `v0.17.0` published on 2026-12-29. The twelve files were downloaded without signing in: checksums and signature are good.

## 2026-12-29: lots T81 and T82, Tidhold Sync sends what changed at once (ADR 0073)

- Direct rounds send and receive new and modified files without a whole comparison, in both directions. Deletions, moves and doubtful cases still go through the comparison and its rest. New setting `MaximumDirectRest`.
- A comparison of a real folder of 163,000 files went from 8.1 to 3.1 seconds, and the memory kept after it from 246 to 158 MB (measured on one comparison alone, not in the whole application).
- An independent review found seven defects before the commit, each reproduced by a test and corrected: rounds back to back while files keep coming, an excluded folder sent after a rename on both sides, a move seen halfway sent as new, and four smaller ones.
- Known limit, older than this lot: a move that happens in the middle of a whole comparison may be taken for a deletion and a new file. The file is kept in the trash, but its versions, shares and links do not follow.

## 2026-12-29: corrections before 0.18.0

- A fresh reviewer, without knowledge of the project, read the synchronisation engine and the `Sync` and `Dav` parts of the server, looking only for simultaneous requests and network failures. Eight findings, all older than T81. Seven were reproduced by a test, then corrected:
  - a file added at the very moment of an upload to the same name was replaced (its content went to the versions),
  - a file being read by someone else was taken for a conflict of names, and the parts already sent were thrown away. The server now answers 423,
  - the limit of uploads at the same time stopped the whole folder. One file waits, the downloads and deletions go on,
  - a connection reset in the middle of an answer was told as a problem of the disk,
  - a clock that was ahead put off the complete listing until that date,
  - a full disk during a pause left the link in use until the program ended,
  - a change of folder given up at its last step left a link that no longer ran.
- Known limit: deleting a folder on the server also takes a file added to it at that very moment. It goes to the trash with the folder and can be restored.
- Blind review of the whole code by Antigravity (Gemini Neon Extra, on a copy without the documentation, no file changed). Fifteen findings, each checked in the code. Corrected, with a test that failed first unless said otherwise:
  - a folder whose name a file of the server takes was renamed with what the user had left out of it, which was then sent. The folder now stays, and the application tells it,
  - on a disk without hard links, an upload, a deletion or a restore could take the name of a file being replaced. Every upload now holds the home while it takes its place, which also covers a folder moved at that instant,
  - a home move cut short by a stop could delete a folder that was already in the new place. Only a copy marked by the move itself is removed,
  - a sign-in that waited for its second factor survived a change of password for up to five minutes,
  - the sessions of an account that is disabled, or whose second factors are reset, now end on their next request, chat streams included. The deletion of an account does the same for the chat,
  - two requests at once could turn on the authenticator app twice, and the first recovery codes shown were already dead,
  - a drop link did not ask again, once the files had arrived, whether it was still open, its owner active and its folder in place,
  - signing out of a browser that blocks notifications left it subscribed, and so did a session that had ended by itself when someone else signed in,
  - a query on an address book could hold thousands of conditions. At most 100 now,
  - two settings that depend on each other, changed at once, could be stored together and keep the server from starting,
  - a storage location that is itself a link was left out of the backups without a word. What it leads to is copied,
  - after a restore stopped half-way, the server started on incomplete files. It stays stopped. The database and the files are put in place in one step each (the database without a test of its own: it needs a power cut),
  - the purge of the calendar trash could delete a calendar restored at that instant (no test: the moment cannot be provoked).
- Left as they are, on purpose:
  - an upload into a share finishes if the share is withdrawn in its last milliseconds, which is the same as finishing just before,
  - whoever holds a valid invitation can ask for its password to be computed and leave before the end, again and again. The limits on simultaneous computations and on requests bound it.
- Not read by that review: the migrations, the language files, the styles and views of the desktop application, the tests of the interface.

## 0.18.0 (2026-12-29)

- Full verification passed, Quality Gate included. Server tests also passed on Linux (2,097 passed, 2 skipped).
- Archives tested: fresh install, update from 0.17.0 and rollback in Docker and in a Proxmox container, one start of the server per update, Office previews with the real LibreOffice, the Restart button with a second factor, a real synchronisation through an HTTPS proxy, a restore stopped half-way. Not run: the Windows installer.
- Scans: no finding at or above Medium. CodeQL and Semgrep: no open result.
- Whole application measured on Windows with 160,000 small files and a local server. The memory is not lower than in 0.17.0: 334 MB private after the first comparison against 341, then 415 against 342 after three new files. The gain measured on one comparison alone (T81, T82) does not show in the whole application.
- In the same trial a new file reached the server in 26 seconds for the first one, then 2.2 seconds. With 0.17.0 none arrived within 120 seconds, but its first comparison had not been seen to end after 25 minutes, so the two figures are not a fair comparison.
- `v0.18.0` published on 2026-12-29. The twelve files were downloaded without signing in: checksums and signature are good.

## Lot T84: memory of Tidhold Sync (2026-12-29)

- A comparison streams both sides and holds only the differences (ADR 0074). The planner is unchanged. The former whole reading stays for the rare cases, and is the reference of 18,000 random states in the tests.
- Antigravity was asked the same question without knowing the solution, and came to the same one. It also proposed to draw the window without the graphics card.
- Whole application, 160,000 files in 40,000 folders, at rest: 171 MB instead of 319, peak 174 MB. Without the window: 61 instead of 214. The full listing of the server, once a day: peak 231 MB, then 191.
- Reviewed by Antigravity: no file lost or wrongly deleted. Five states where the new reading decided otherwise than the former one were corrected, each with a test. The most serious sent a folder the user had left out, after a rename among many files alike. The random states were widened, and 84,000 of them gave no difference.
- Left as it was before this lot: if the program is cut in the instant after an accident was dealt with, and before the choice of a renamed folder is saved, that choice is lost.
- Lot T85, decided by the maintainer: the processor draws the window, and a setting gives it back to the graphics card (ADR 0075). About 85 MB at rest on the same folder. The pages look the same, moving content is a little less smooth.

## Preparation of 0.19.0 (2026-12-29)

- The update trial showed a defect of the restore, in the published versions too. After a restore that stopped half-way, a second one that failed before it changed anything started the server again, on incomplete files that Tidhold Sync would take for deleted. An unfinished restore is now noted in the installation folder, before anything changes. The script that starts the server refuses while the note is there, so a restart of the machine, an update or a rollback cannot start it either.
- The second restore failed because it ran within the same second as the first, and found the files set aside by the first in its way. Each restore now has its own folder.
- The first version of this correction was reviewed by Antigravity, which found the ways around it: update, rollback, restart of the machine, `lockdown` and `recover-admin`. It also found that a backup disk that goes away in the middle passed for a copy without those folders. No test of its own for that one, nor for the return of the log of the database.
- The update trial then showed that an update kept the start script of the older release, so existing servers would not have been protected. `get-tidhold.sh` now replaces it, and the installation test checks it. An update made by hand with `tidholdctl update <archive>` replaces neither this script nor the service file.
- Left as it is: a scheduled backup still runs while a restore is unfinished, and may copy an incomplete state. The older copies stay.
- Tidhold Sync 0.18.0 and 0.19.0 were timed one after the other on 700 small files: about 8 seconds each way for both. The pause of a minute seen now and then comes from the limit of requests of the server, with both versions.
- Full verification passed on the tagged commit, Quality Gate included. One earlier run failed because pages stopped loading in the browser tests, twice, for every test at once. The same tests then passed three times without a change. Cause not found.
- Archives tested: fresh install, update from 0.18.0 and rollback in Docker and in a Proxmox container, a restore that fails twice then succeeds, a synchronisation through an HTTPS proxy with Tidhold Sync replaced on the same state. The Windows application was started from the archive. Not run: the Windows installer. Not checked in the Proxmox container: the Office previews and the Restart button, because the trial account could no longer sign in with enough rights.
- Scans: one alert, an SQL injection reported by ZAP on `/api/files/versions`. False, replayed in a test and recorded in `security/accepted-findings.json`. CodeQL and Semgrep: no open result.
- `v0.19.0` published on 2026-12-29. The twelve files were downloaded without signing in: checksums and signature are good.

## 2026-12-29: lot T83 done

- Protected folders (ADR 0076): table `ProtectedFolders`, `FolderProtection` asked by every change of the server, routes `/api/protected-folders` for the site only, settings `Tidhold:ProtectedFolders:UnlockDuration` and `MaximumPerAccount`.
- Tidhold Sync: actions `Restore` and `MoveBack`, question of its own when many protected files changed, `--protected` on the command line.
- Blind review by Antigravity: other names of the same folder (`DiskNames`), names changed only by their case (`LockedNames`), answers mixed between two questions, locking during a change. Fixed, each with a test.
- Left for the maintainer: a session and the password are enough to change the second factors of an account, and deleting an account does not ask an administrator for their password again. Both are older than this lot.
- A share does not show which of its subfolders are protected: the change is refused with a message.

## 2026-12-30: lot T86 done

- Second factors (ADR 0077): `SecondFactorChangeGuard.AuthorizeFactorChangeAsync` asks for a recent confirmation, given at `/api/account/reauthentication`, which also takes a recovery code.
- Left for the maintainer: deleting an account does not ask an administrator for their password again.

## 2026-12-30: lot T87 done

- Trash: `TrashScreen.svelte` reads its list again every 15 seconds while the page is visible, except with a filter. The server already emptied everything: what came back afterwards had been deleted meanwhile, by Tidhold Sync for example.

## 2026-12-30: lot T88 done

- The end of a share is written in the activity of its owner and of those who lose access (ADR 0078): `ShareEndRecorder`, marks `ShareEnd` and `Person` on `ActivityEntry`. **Remove** asks first, **Stop sharing** names everyone concerned.
- Not covered: a member removed from a group, or a group deleted.

## 2026-12-30: lot T89 done, complete blind review before 0.20.0

- Angle: requests at the same moment, and operations that stop half-way. Fifteen findings by Antigravity, each checked in the code. Fixed, each with a test that failed first unless said otherwise:
  - A deleted account whose session was still open could end the server by turning notifications on (`PushDeviceRegistry`). The time a deleted account lost its sessions also survives a restart now.
  - A deletion of an account given up while an upload ran left its files read-only until the next restart.
  - The scheduled backup ran after a restore stopped half-way, passed its check and pushed good copies out.
  - The copy of the database made before a migration kept its final name when it was cut short, and a rollback would have taken it.
  - Tidhold Sync: a disk that fails while it is read, or refuses the last mark of a round, now makes the next round compare without deleting. A full disk is no such case.
  - Lockdown: app passwords and open sessions of an administrator whose role was taken back meanwhile.
  - Public links: wrong passwords sent at once all passed before the first was counted.
  - Chat: the members are read under the write lock. Calendars: the memory of deletions is bounded. WebDAV on Windows: a destination that holds the source under another case.
  - Backups: a busy destination on a full disk was taken for a read-only one (no failing test: it needs a full disk).
- Set aside: `tidholdctl lockdown` against a server process already taken over, which can write to the database anyway. A recovery code for administrator actions: it already opens the session and changes the second factors (ADR 0077). A WebDAV overwrite that fails after the old file went to the trash: the file stays there.
- Moved to T90: the listing of a whole home holds every original date in memory, and an account can hold about twice its quota with unfinished uploads.

## Preparation of 0.20.0 (2026-12-30)

- Full verification passed on the tagged commit, Quality Gate included. Under Linux, `Run_WhenTheRestIsLong_StillSendsAndReceivesWhatIsNew` ran out of time once on a loaded machine, then passed six times out of six alone.
- Archives tested: fresh install, update from 0.19.0 and rollback in Docker, update from 0.18.0 in a Proxmox container with the Office previews and the restart button, a restore that fails twice then succeeds, Tidhold Sync replaced on the same state through an HTTPS proxy, a file of a protected folder changed on the computer and put back.
- Not run: the Windows window of 0.20.0. Only one copy runs per user, and the maintainer's was open. Its tests without a screen pass. The arm64 archives were not run either.
- Scans: nothing at or above medium. CodeQL and Semgrep: no open result.
- Complete reviews by Antigravity use up its weekly allowance. From now on: the changes only before a minor version, the whole code before a major one or on request.
- `v0.20.0` published on 2026-12-30. The twelve files were downloaded without signing in: checksums and signature are good.

## 2026-12-30: lot T90 done, memory and limits of the server

- The full listing for Tidhold Sync reads the original dates for 1000 entries at a time (`Tidhold:Sync:EntriesReadAtOnce`). Measured on 100,000 files: what stays in memory goes from 22 to 34 MB down to 1 MB at most, the whole process under Linux grows by 5 to 16 MB instead of 24 to 39 MB, and the first line comes in less than 0.1 s instead of 0.2 to 0.5 s. The total time hardly changes.
- The received parts of unfinished uploads count in the quota, and each part is checked again. An upload that replaces a file may use its size on top of the limit until it ends.
- Deleting an account, and deleting its kept files, ask for the password and the second factor again.
- One review by Antigravity, of the change only: the size of a replaced file counted once for each upload that waits. Fixed, with a test. Set aside: a file sent in parts counts twice for a few milliseconds when it is published.
- Not changed: the free space kept on the disk can still be passed by a few parts that arrive together.

## 2026-12-31: lot T91 done, Tidhold Sync with a second computer

- First synchronisation: "Tidhold is right" replaces what differs (old versions in the trash) and asks before anything about the files that are only on the computer (ADR 0079). Also `--tidhold-is-right` and `--only-here` in the command.
- Many conflicts are settled at once, for all folders or one, after a confirmation. A file written since the last round stays in the list.
- Exclusions known to the other computers of the account (ADR 0080): offered when a folder is linked, told when they change, and kept the same only between computers where the box is ticked. New table `SyncChoices`, new settings `Tidhold:Sync:MaximumChoicesPerAccount`, `MaximumChoicesBytes`, `ChoicesRetentionDays`, and `ChoicesInterval` in Tidhold Sync.
- Files to compare are counted apart from those to copy. A folder that has the mark of another computer is told as such, with a button to take it back.
- One review by Antigravity, of the change only: seven findings, all confirmed and fixed. Two could lose a choice or a version: a computer cut off during an exchange could undo a later exclusion, and "keep the copies" could keep the older of two copies.
- Found by a test: an exchange that ended while the user removed a folder wrote its profile again, and the folder came back. The profile is now written under the lock of the other changes.
- Not tried with the real window on two computers.

## Preparation of 0.21.0 (2026-12-31)

- Static analysis (Semgrep, CodeQL): no open result.
- Review by Antigravity of what changed since 0.20.0: twelve findings, checked in the code. Fixed, with tests that failed first for most:
  - Ticking "keep the same exclusions" could empty the list of the computer, when another one had ticked it with nothing left out. The lists are now added together.
  - A decision saved with an exclusion was told in two steps, and a list read before a change of the user was applied after it.
  - Many conflicts: an older copy could take the place of the original when the latest one had just changed, and a file received since the question kept an old date that hid it.
  - "Tidhold is right" stayed in force as long as a folder could not be renamed, and decided of later conflicts.
  - The exclusions taken at the first link are in place from the start. A link that goes to another folder forgets what it had in common.
  - A link removed during an exchange left its list on the server for a year.
  - Quota: a part under way was counted twice when another upload began, and an upload published just before a stop of the server used its place for three days.
- Set aside: copies made by computers in different time zones may be put in the wrong order. An upload counts twice for a few milliseconds when it is published.
- Checks: `verify.ps1` green with the Quality Gate PASSED (4199 tests and 149 in a browser), synchronisation tests green under Linux.
- Trials of the archives: fresh install, update from 0.20.0 and rollback in Debian and in an unprivileged Proxmox container, Office previews and restart button included.
- The real window on two simulated computers under Linux: seven conflicts settled at once, except the one changed after the question, and the exclusions of both added together. "Tidhold is right" was tried with the command.
- Security scans: ZAP, Nuclei, Schemathesis and 36,970 WebDAV requests, nothing medium or above. Semgrep and CodeQL again after the fixes: no open result.
- Not run: the Windows window of 0.21.0 and the arm64 archives.
- To correct: the texts of Tidhold Sync use the plural for a single conflict or file.
- `v0.21.0` published on 2026-12-31. The twelve files were downloaded without signing in: checksums and signature are good.

## T92: after a first use on Linux (2027-01-01)

Reported with 0.21.0 on Pop!_OS and Windows: more than 200 MB, a settled conflict still on the page, 1,800 files gone from one side without saying which.

- Memory: the daily listing of the server was held whole, and .NET kept its memory. It now goes to a temporary table as it arrives (ADR 0081).
- Conflicts: a round that began before the answer told of them again. What is no longer there is left out of its result, and the buttons wait while an answer is applied.
- Deletions: the page and the command tell the number and the places for each side.
- One review by Antigravity of the change: three findings, checked and fixed. A full temporary disk could leave a transaction open, and a notice could hide another one.
- Measured on Linux with 140,000 files and no window: 168 MB after a full listing, 238 before, 165 at rest. A first link takes 285 MB, 307 before. Not measured on Windows.
- Checks: `verify.ps1` green with the Quality Gate PASSED (4215 tests and 149 in a browser), synchronisation tests green under Linux.
- Seen on the way: a first comparison of files already on both sides is slow, each file asks for a request and a write on the disk.

## Preparation of 0.21.1 (2027-01-01)

Only Tidhold Sync changes, the code of the server is the one of 0.21.0. The tag is local and the archives are signed.

- Trials of the archives: fresh install, update from 0.21.0 with Tidhold Sync on the same state, and update from 0.20.0 with rollback in an unprivileged Proxmox container.
- The real window under Linux: a conflict settled with two quick clicks does not come back, and files gone from both sides are told side by side.
- Security scans: ZAP, Nuclei, Schemathesis and 37,316 WebDAV requests, nothing medium or above. The first run stopped on an internal error of ZAP, so all the scans were run again. CodeQL: no result. Semgrep: one false alert, recorded in `security/accepted-sast.json`.
- Not run: the Windows window of 0.21.1 and the arm64 archives.
- `v0.21.1` published on 2027-01-01. The twelve files were downloaded without signing in: checksums and signature are good.

## T93: exclusions compared both ways (2027-01-01)

- The page of a folder said only what another computer left out in addition. It now compares both ways and says when the lists are the same, with the date of each.
- A list taken for one folder of Tidhold stayed when another one was chosen before linking. Corrected. It may explain exclusions of one folder found on another, which was reported and is not confirmed.
- The filters of the main folder, proposed to a new one, are now told as such.
- The folder of the settings is refused with its real reason, and so are the folders inside it.
- Checks: `verify.ps1` green with the Quality Gate PASSED, synchronisation tests green under Linux.

## T94: computers found again (2027-01-01)

- The server keeps one line for each computer (`SyncComputers`, migration `20270101175551`), under `/dav-sync/computers`. Two new settings limit their number and size.
- The application writes it after each change, unless `KeepComputerInTidhold` is off. The sign-in page links the folders again (ADR 0082).
- The command line makes no backup.
- A blind review found eight defects, all corrected with a test when one could show them: an account changed during a backup, a server content with something missing, a path that cannot exist, a page with no way out, a folder below the main one refused, a request that held the window.
- `Run_WhenTheRestIsLong_StillSendsAndReceivesWhatIsNew` failed once under Linux while the verification was running. Replayed with busy processors: the test gave up after 20 seconds, then closed the database under the runner. The application is not at fault. The limit of the test is now two minutes.
- Linux tests, alone on the machine: D 242, S 568, E 12, H 133, no failure.
- Full verification green: 4264 tests, 149 in a browser, Quality Gate PASSED. A path in one test was renamed afterwards, and its class run again.

## T95: deletions shown, and an icon of its own

- Seen with 14,032 deletions after a large move: the page still told "16 of 16 files", as if it were stuck. About 16 deletions per second, one request each.
- Memory of 0.21.1 on Windows, at rest, with about 100,000 followed entries: 118 MB of its own (private), 228 MB with the shared libraries of the system. Peak of 469 MB since the start, which included 33,000 deletions. The peak is still to be looked at.
- Full verification green: 4267 tests, 149 in a browser, Quality Gate PASSED. Not seen yet: the icon in the real window, on Windows and on Linux.

## T96: memory after a large move (2027-01-02)

- Cause of the peak: with an exclusion that is a path, any folder that was gone made the comparison hold both sides whole, in case it only had a new name.
- It is now held whole only when a renamed folder holds a choice, or when the last name of a choice stands somewhere it may have gone to.
- Checked against the whole comparison on 108,000 random states where choices are always set: 35,651 light readings, no difference. A rule made wrong on purpose was caught. Two of these series stay in the tests.
- A blind review gave three states where the rule could be wrong. Two were real and are corrected, each with a test: a file moved into a folder left out under another case, and a choice below what was a file. The third does not happen, and its test stays.
- Whole application under Linux, 140,000 entries, a third moved away: 146 MB more than at rest with 0.21.1, 67 MB now. Not measured on Windows.
- Left as it is: this memory is held while the deletions run, and each deletion is one request.
- Found by the full verification, apart from memory: a conversation hidden right after a message was sent could come back, because the message reached the server after the choice. Hiding now waits for it.

## Review before 0.22.0 (2027-01-02)

- Antigravity read what changed since 0.21.1 and gave twelve findings. Eleven were real and are corrected, with tests. The one about patterns does not happen, and its test stays.
- The serious one: a folder left aside or refused while a computer was found again would have been downloaded, or sent, with the main folder.
- The others: settings taken in one write and told when they fail, the account read by the search kept until the end, a list taken from another computer forgotten with its folder, a backup on its way when the user disconnects, and a limit of 256 KB for the backup of one computer.
- The trial of the real window showed a long file name over the next column of the recent changes. It is cut before its extension now, and the tip tells the whole path.
