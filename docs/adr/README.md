# Architecture Decision Records

| ADR | Title | Status | Date |
|-----|-------|--------|------|
| [0001](0001-aspnet-core-api-with-svelte-interface.md) | ASP.NET Core API with a compiled Svelte interface in one process | accepted | 2026-12-18 |
| [0002](0002-modular-monolith.md) | Modular monolith with compiled modules | accepted | 2026-12-18 |
| [0003](0003-storage-model.md) | SQLite for metadata, files on disk behind storage locations | accepted | 2026-12-18 |
| [0004](0004-updates-and-rollback.md) | Releases side by side, health checks and rollback | accepted | 2026-12-18 |
| [0005](0005-security-baseline.md) | Security baseline for an Internet-facing instance | accepted | 2026-12-18 |
| [0006](0006-accounts-and-sign-in.md) | Accounts, sign-in and protection against guessing | accepted | 2026-12-19 |
| [0007](0007-interface-routing-and-api-client.md) | Interface routing in the URL fragment, one API client | accepted | 2026-12-19 |
| [0008](0008-file-storage-and-access.md) | File storage layout, path rules and the single access point | accepted | 2026-12-19 |
| [0009](0009-shares-between-users.md) | Shares between users and groups | accepted | 2026-12-19 |
| [0010](0010-public-links.md) | Public links | accepted | 2026-12-19 |
| [0011](0011-thumbnails-and-previews.md) | Thumbnails with libvips, document previews with LibreOffice on demand | accepted | 2026-12-19 |
| [0012](0012-release-control-tool.md) | A release control tool and a version file instead of a link | accepted | 2026-12-19 |
| [0013](0013-moving-a-home-between-locations.md) | Moving a user's home between storage locations | accepted | 2026-12-19 |
| [0014](0014-security-test-suite.md) | Security test suite against a throwaway local instance | accepted | 2026-12-19 |
| [0015](0015-visual-design.md) | Visual design of the interface | accepted | 2026-12-19 |
| [0016](0016-data-protection-keys.md) | Data Protection keys in the data folder, under a fixed application name | accepted | 2026-12-20 |
| [0017](0017-signed-releases.md) | Signed releases checked against a key installed once | accepted | 2026-12-20 |
| [0018](0018-thumbnails-in-a-separate-process.md) | Thumbnails made in a separate, sandboxed process | accepted | 2026-12-20 |
| [0019](0019-trash.md) | Trash beside the homes, one row per deleted entry | accepted | 2026-12-20 |
| [0020](0020-account-deletion.md) | Account deletion sets the files aside until an administrator removes them | accepted | 2026-12-20 |
| [0021](0021-storage-quotas.md) | Storage quota per user, counted from the home and the trash | accepted | 2026-12-20 |
| [0022](0022-secrets-at-rest.md) | Second-factor secrets encrypted in the database, files left to disk encryption | accepted | 2026-12-21 |
| [0023](0023-diagnostics-and-notifications.md) | Diagnostics page and alerts by ntfy or e-mail, checked inside the server | accepted | 2026-12-21 |
| [0024](0024-settings-from-the-administration.md) | Settings edited from the administration, stored in the database, locked where they open the server | accepted | 2026-12-21 |
| [0025](0025-interface-languages.md) | Interface languages in one JSON file per language, chosen per account | accepted | 2026-12-21 |
| [0026](0026-chat-module.md) | Chat module over server-sent events, in the same process | accepted | 2026-12-21 |
| [0027](0027-webdav-with-app-passwords.md) | WebDAV access to the home, signed in with app passwords | accepted | 2026-12-21 |
| [0028](0028-file-versions.md) | Earlier versions of a replaced file, kept in the trash folders | accepted | 2026-12-21 |
| [0029](0029-webdav-shares-and-locks.md) | WebDAV on shared folders, and locks that hold | accepted | 2026-12-21 |
| [0030](0030-search-by-name.md) | Search by name, reading the disk at each search | accepted | 2026-12-21 |
| [0031](0031-server-texts-in-the-accounts-language.md) | Server texts in the account's language, from the interface's files | accepted | 2026-12-21 |
| [0032](0032-drop-links.md) | Drop links, and link pages in the visitor's language | accepted | 2026-12-21 |
| [0033](0033-media-in-the-browser.md) | Photos, videos and music shown in the browser | accepted | 2026-12-21 |
| [0034](0034-activity-and-notifications.md) | Activity feed, and digests by e-mail or ntfy | accepted | 2026-12-21 |
| [0035](0035-installable-app.md) | Installable app with a service worker that keeps the shell only | accepted | 2026-12-21 |
| [0036](0036-last-administrator-and-chat-retention.md) | An active administrator is always kept, and chat messages leave only by retention | accepted | 2026-12-21 |
| [0037](0037-setting-levels-and-reauthentication.md) | Three levels of settings, and a new confirmation for the sensitive ones | accepted | 2026-12-21 |
| [0038](0038-chat-directory-presence-and-group-membership.md) | People one can write to, presence, and the states of a group membership | accepted | 2026-12-21 |
| [0039](0039-allowed-networks-and-automatic-bans.md) | Allowed networks in the database, and automatic bans | accepted | 2026-12-22 |
| [0040](0040-lockdown-and-administrator-recovery.md) | Lockdown, and taking back an administrator account | accepted | 2026-12-22 |
| [0041](0041-api-tokens-stable-api-and-service-accounts.md) | API tokens, a stable API, and service accounts | accepted | 2026-12-22 |
| [0042](0042-alerts-by-webhook.md) | Alerts by webhook | accepted | 2026-12-22 |
| [0043](0043-argon2id-password-hashing-and-leaked-passwords.md) | Argon2id password hashes, a bound on their computations, and leaked passwords refused | accepted | 2026-12-22 |
| [0044](0044-entity-tags-folder-app-passwords-and-text-editor.md) | Entity tags and conditional writes, app passwords limited to one folder, and a text editor | accepted | 2026-12-22 |
| [0045](0045-calendars-and-contacts.md) | Calendars and contacts over CalDAV and CardDAV, in the database | accepted | 2026-12-22 |
| [0046](0046-side-bar-layout-and-coloured-icons.md) | Side bar layout, account menu and coloured icons drawn in-house | accepted | 2026-12-22 |
| [0047](0047-public-links-page-and-moved-expiry.md) | Public links page and a link's expiry moved after creation | accepted | 2026-12-22 |
| [0048](0048-calendars-in-the-trash-and-plain-http-page.md) | Calendars and address books in the trash, and a page for plain HTTP | accepted | 2026-12-22 |
| [0049](0049-vcard-4-and-calendar-file-import.md) | vCard 4.0 stored as sent, and the import of calendar and contacts files | accepted | 2026-12-22 |
| [0050](0050-scheduled-backups-with-tidholdctl.md) | Scheduled backups with tidholdctl, hard-linked copies and a status the server reads | accepted | 2026-12-23 |
| [0051](0051-sandbox-probed-under-the-service-restrictions.md) | Sandbox probed under the service restrictions, and failed previews reported as failures | accepted | 2026-12-23 |
| [0052](0052-migration-from-nextcloud.md) | Migration from Nextcloud with tidholdctl, over the network, one account at a time | accepted | 2026-12-23 |
| [0053](0053-fuzzing-the-parsers-and-the-api.md) | Fuzzing of the parsers with SharpFuzz and AFL++, and of the API with Schemathesis | accepted | 2026-12-23 |
| [0054](0054-what-1-0-keeps-compatible.md) | What version 1.0 keeps compatible, and the tests that hold it | accepted | 2026-12-24 |
| [0055](0055-web-push-notifications.md) | Notifications on the phone with Web Push, encrypted and signed by Tidhold itself | accepted | 2026-12-24 |
| [0056](0056-icu-shipped-with-the-release.md) | ICU shipped with the release, and names composed once on update | accepted | 2026-12-24 |
| [0057](0057-authorization-matrix-static-analysis-and-adversarial-review.md) | Authorization matrix, static analysis, mutation testing and adversarial review | accepted | 2026-12-24 |
| [0058](0058-documents-shown-inside-tidhold-on-phones.md) | Documents shown inside Tidhold on phones, with PDF.js | accepted | 2026-12-26 |
| [0059](0059-tidhold-sync-client.md) | Tidhold Sync, a folder synchronisation client for Windows and Linux | accepted | 2026-12-26 |
| [0060](0060-packages-and-updates-of-tidhold-sync.md) | Packages and updates of Tidhold Sync, with Velopack and our own signature | accepted | 2026-12-26 |
| [0061](0061-several-folders-in-tidhold-sync.md) | Several folders of the computer in Tidhold Sync | accepted | 2026-12-27 |
| [0062](0062-request-limit-of-the-synchronisation.md) | A request limit apart for the synchronisation | accepted | 2026-12-27 |
| [0063](0063-choices-for-pending-deletions-and-a-narrower-main-folder.md) | Choices for pending deletions, and a main folder that goes with one folder | accepted | 2026-12-27 |
| [0064](0064-update-command-with-the-script-of-the-release.md) | Updating with `tidholdctl update` alone | accepted | 2026-12-27 |
| [0065](0065-verification-on-github.md) | The checks of `verify.ps1` run on GitHub too | accepted | 2026-12-27 |
| [0066](0066-shares-of-a-single-file.md) | Shares of a single file | accepted | 2026-12-27 |
| [0067](0067-shares-in-tidhold-sync.md) | Folders and files shared by others in Tidhold Sync | accepted | 2026-12-27 |
| [0068](0068-corrections-after-the-complete-review.md) | Corrections after the first complete blind review | accepted | 2026-12-28 |
| [0069](0069-exclusion-filters-in-tidhold-sync.md) | Exclusion filters in Tidhold Sync | accepted | 2026-12-28 |
| [0070](0070-files-left-alone-in-a-tree.md) | Files left alone, shown in a tree | accepted | 2026-12-28 |
| [0071](0071-lighter-search-for-changes.md) | A lighter search for changes in Tidhold Sync | accepted | 2026-12-28 |
| [0072](0072-people-to-share-with-in-a-list.md) | People to share with, in a list | accepted | 2026-12-28 |
| [0073](0073-send-what-changed-at-once.md) | Send and receive what changed at once | accepted | 2026-12-29 |
| [0074](0074-memory-that-hardly-grows.md) | Memory that hardly grows with the number of files | accepted | 2026-12-29 |
| [0075](0075-window-drawn-by-the-processor.md) | The window is drawn by the processor | accepted | 2026-12-29 |
| [0076](0076-protected-folders.md) | Protected folders | accepted | 2026-12-29 |
| [0077](0077-second-factor-asked-before-it-changes.md) | The second factor is asked before it changes | accepted | 2026-12-30 |
| [0078](0078-the-end-of-a-share-leaves-a-trace.md) | The end of a share leaves a trace | accepted | 2026-12-30 |
| [0079](0079-first-synchronisation-and-many-conflicts.md) | The first synchronisation of a folder that holds files, and many conflicts | accepted | 2026-12-31 |
| [0080](0080-exclusions-known-to-the-other-computers.md) | Exclusions known to the other computers | accepted | 2026-12-31 |
| [0081](0081-full-listing-read-in-pieces.md) | The full listing of the server never held in memory | accepted | 2027-01-01 |
| [0082](0082-computers-found-again-after-a-new-installation.md) | Computers found again after a new installation | accepted | 2027-01-01 |
