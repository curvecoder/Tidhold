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
| T12 | Ready for the first deployment: Data Protection keys kept in the data folder (sessions survive restarts and updates), release archives signed, then install, update, rollback, fail2ban and TLS checks on the real LXC behind Nginx Proxy Manager | code done. Real LXC checks pending |
| T13 | Hardening: thumbnails made in a separate sandboxed process, systemd unit tightened (`systemd-analyze security`), outbound connections blocked from the container, administration restricted to the local network (setting and NPM guide), second factor or passkey required for administrators, alerts on vulnerable dependencies (Dependabot, `dotnet list package --vulnerable`), fuzzing of the parsers (paths, names, Range, archives), adversarial review, `SECURITY.md`. Guide for the operator: offline immutable backups (Proxmox Backup Server) and NPM settings | done |
| T14 | Trash: a deletion moves files to the owner's trash, restore from the interface, emptied after a retention period (setting) (ADR 0019) | done |
| T15 | Account deletion (home kept in `deleted`, then removed by an administrator) and storage quota per user (ADR 0020, ADR 0021) | done |
| T15b | Secrets at rest: authenticator keys encrypted in the database with Data Protection. Disk encryption in Proxmox (LUKS or ZFS) documented in the hardening guide instead of encrypting files in Tidhold (ADR 0022) | done |
| T16 | Operations: diagnostics page with a report export (no secrets), notifications by e-mail or ntfy (disk nearly full, repeated errors, failed update) | done (ADR 0023) |
| T17 | Settings from the administration: the settings an administrator changes at run time (limits, durations, quotas, retention) edited in the interface, validated and applied without restart where possible, each change in the security log. Per-user values where they apply (request limit of signed-in users, quotas). Settings that open the server (`Urls`, `KnownProxies`, allowed networks) stay in the file | done (ADR 0024) |
| T18 | Languages: interface and e-mails in English and French, chosen per user with the browser's language as default. One translation file per language, so a language is added without code, and a test checks every language has every key | done for the interface (ADR 0025). Notification e-mails stay in English |
| T19 | Folder download as a streamed zip archive, for the owner, shares and public links (moved into 0.3.1) | done |
| T20 | Chat module: conversations between users and groups, module switched on or off by the administrator (ADR 0002) | done: server-sent events instead of SignalR (ADR 0026) |
| T21 | WebDAV: mount the files on a computer or a phone app, with app passwords instead of the account password | done: home only, locks not enforced (ADR 0027) |
| T22 | File versions: a replaced file keeps its previous versions for a set time, listed and restored from the file panel. Versions count in the quota | done (ADR 0028) |
| T23 | WebDAV on shared folders, and locks enforced (a file locked by one device cannot be written by another until unlocked or expired) | done (ADR 0029) |
| T24 | Search by name in the home and the shares, from the top bar | done (ADR 0030) |
| T25 | Server messages and e-mails in the account's language (English and French), with the same translation files as the interface | done (ADR 0031) |
| T26 | Public links, continued: drop links (a visitor without an account sends files into a folder without seeing it, with expiry, size limit and optional password) and public link pages in the visitor's language | done (ADR 0032) |
| T27 | Photos and media: gallery view of a folder, full-screen viewer with swipe, video and music played in the browser, also through public links | done (ADR 0033) |
| T28 | Activity and notifications: feed of what happened in the user's files and shares (shared with you, files added, link about to expire), by e-mail or ntfy when the user wants | done (ADR 0034) |
| T29 | Installable app (PWA): home-screen icon, full screen, share photos from the phone into Tidhold. Guide for automatic photo backup with a WebDAV app | done (ADR 0035) |
| T30 | Documentation: user guide with screenshots and architecture, EN and FR | done |
| T31 | Fixes: no action may leave zero active administrators (disable, remove the role, delete). Settings table aligned. Chat: hide a conversation instead of leaving it, removal of old messages only by `Chat:RetentionDays` (0 keeps them) | done (ADR 0036) |
| T32 | Settings: the description of each setting in the interface, EN and FR, checked by a test. Locks set per setting instead of per section. Sensitive settings changed from the interface after the password and second factor are typed again, logged and reported to the other administrators | done (ADR 0037) |
| T33 | Music player that stays on every page: play, pause, next, stop, a queue ("play the folder", "add to the queue"), controls on the phone's lock screen | done |
| T34 | Chat: a list of the people one can write to, set by the administrator, and presence that each person can hide. Leave a group conversation with a notice to the others, come back from "Left conversations". Only the creator removes someone, who can then come back only when the creator invites them again. Every member invites people or groups | done (ADR 0038) |
| T35 | Allowed networks: a tab for the administration networks, now set from the interface, and an optional list for the signed-in area. Public and drop link pages stay open. A list without the caller's address is refused, and `tidholdctl` can empty it. Automatic bans: an address locked out several times in a short time goes to the block list for a set duration, kept in the database, shown as automatic and lifted by an administrator. Allowed networks and known proxies are never banned | done (ADR 0039) |
| T36 | Emergency: `tidholdctl lockdown` signs everyone out and suspends public links, `tidholdctl recover-admin` gives a one-time link to take back an administrator account | done (ADR 0040) |
| T37 | API and monitoring: API tokens with limited rights, expiry and optional networks, sent as a Bearer header. Stable `/api/v1` with a published OpenAPI document and a test against breaking changes. A read-only monitoring token and `/api/v1/status` for Home Assistant. Alerts by webhook. A service account that writes in a conversation with a token, so Home Assistant can send a message to someone in Tidhold | done (ADR 0041, ADR 0042) |
| T37b | Password storage: Argon2id for new passwords, existing hashes converted at the next sign-in, a cap on simultaneous hash computations so that a burst of sign-ins fits in 512 MB, refusal of passwords known to have leaked from a list shipped with Tidhold (no outside service), the same rules for public link passwords. Migrations that cannot run in a transaction are split so that each applies whole or not at all. | done (ADR 0043) |
| T37c | Load tests and capacity: k6 scenarios (browsing, sign-in bursts, simultaneous uploads and downloads, folder archives, chat presence and delivery, WebDAV polling, a realistic mix, a one-hour endurance run). Reference profile 1 vCPU, 512 MB, 30 MB/s disk, then one parameter changed at a time (CPU 1/2/4, memory 256 MB to 2 GB, disk 30 MB/s to unlimited, network 10 to 1000 Mbit/s) and a few typical machines. Each limit is checked to apply before its figures are kept. Capacity page EN/FR with tables, charts and the first limit reached, `scripts/Test-Load.ps1` outside verify.ps1, fixes where it breaks. || done (docs/operations/capacity.md) |
| T38 | French documentation rewritten in natural French from the content, not translated sentence by sentence: user guide, screen pages, architecture and operations guides. Same content as the English | done |
| T39 | KeePass and documents over WebDAV: ETags and conditional writes (an overwrite is refused when the file changed since it was read), app passwords limited to one folder, a text and Markdown editor in the browser, tests with a real WebDAV client, a guide EN/FR to sync a KeePass database and to open and save Office documents from a computer. | done (ADR 0044) |
| T40 | Calendars and contacts: CalDAV and CardDAV for each account, sharing a calendar or an address book with other accounts, tested with Thunderbird, DAVx5 and Apple clients, guides EN/FR. | done (ADR 0045) |
| T41 | Side bar layout: grouped sections on the left with the storage gauge, a top bar with search and the account menu, a "New" menu, coloured file and module icons drawn in SVG, a menu on phones, screenshots redone | done (ADR 0046) |
| T42 | Interface finishing: the last browser confirmations replaced by the app's dialog, the administration header fixed in French, "New text file" in the New menu, the interface split into chunks loaded on demand, hidden conversations listed and shown again, a folder picker to move files, calendar rows and the storage table aligned | done |
| T43 | Public links page: every share and drop link of the account with its expiry and downloads, extended or removed from one place | done (ADR 0047) |
| T44 | Deleted calendars and address books go to the trash, and a clear page instead of an error when the server is opened in plain HTTP without the proxy | done (ADR 0048) |
| T45 | vCard 4 accepted for contacts, import of `.ics` and `.vcf` files from the interface | done (ADR 0049) |
| T46 | Expired public links removed in the background, and contacts without UID no longer duplicated by a second import | done (ADR 0047, ADR 0049) |
| T47 | Scheduled backups: `tidholdctl backup` and `restore` copy the database, the files and the settings in a consistent state to another disk, on a systemd timer, keep a set number of copies, check each copy (integrity of the copied database and a sample of file hashes), and send an alert when a backup fails | done (ADR 0050) |
| T47b | Sandbox and previews on a real container: `get-tidhold.sh` tests the bubblewrap sandbox under the restrictions of `tidhold.service` and writes the fewest relaxed ones to `sandbox.conf`, running the script again repairs the sandbox and Office previews, a failed preview answers 422 or a translated page and shows its reason in the journal and the diagnostics, a read-only backup disk is reported as such (ADR 0051) | done |
| T48 | Migration from Nextcloud: a guide and a command that bring over the accounts, the files with their dates, the calendars and the contacts of an existing Nextcloud || done (ADR 0052) |
| T51 | Fuzzing: coverage-guided fuzzing with SharpFuzz and AFL++ of the iCalendar, vCard, WebDAV and CalDAV XML, Range, import and backup manifest parsers, run on demand in a Linux container, each crash kept as a regression test, and fuzzing of `/api/v1` from its OpenAPI document with Schemathesis in `Test-Security.ps1` || done (ADR 0053) |
| T50 | Preparation of 1.0: the New menu upload test made stable, the full security scans run again, the whole documentation read again in both languages, the API and the data format frozen | done (ADR 0054) |
| T49 | Notifications on the phone: new messages, shares and drops sent to the installed app by Web Push, with an encrypted content | done (ADR 0055) |
| Optional | Online editing (WOPI with Collabora or OnlyOffice): needs a second server of 1 to 2 GB of memory | |
