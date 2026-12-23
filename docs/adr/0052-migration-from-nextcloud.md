# ADR 0052: Migration from Nextcloud with tidholdctl, over the network, one account at a time

**Date**: 2026-12-23
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T48 brings an existing Nextcloud over to Tidhold: the accounts, the files with their dates, the calendars and the
contacts. Nextcloud often runs in Docker or on another machine, with its data in a volume and its database in MySQL or
PostgreSQL. An administrator of Nextcloud cannot read the files of the other accounts through its interfaces. Passwords
are stored as hashes Tidhold cannot use.

On the Tidhold side, files live on disk without an index (ADR 0008), while accounts, calendars and contacts live in the
database. tidholdctl never opens the database: it leaves a request that the server applies at its start (ADR 0039,
ADR 0040). The service itself may only reach the local network (`IPAddressAllow` in `tidhold.service`).

## Decision

**`tidholdctl import-nextcloud <address> <nextcloud-user> [--into <user-name>]`, run as root, one account at a time.** It
signs in to Nextcloud with an app password of that account, read from `TIDHOLD_NEXTCLOUD_PASSWORD` or typed without echo.
It never takes it on the command line, where other accounts of the machine could read it.

1. Over WebDAV, OCS, CalDAV and CardDAV it reads the display name and the e-mail address, then exports each calendar and address book the account
   owns (Nextcloud's `?export`), leaving out birthdays and those shared by others.
2. It leaves a request in the data folder, as for `recover-admin`, with the display name, the e-mail address, the token hash of an invitation
   link and the exported collections, then restarts the server. At its start the server creates the account if it does not
   exist, with the invitation link, creates its home, and imports each collection into the calendar or address book of
   the same name (created when missing) through the importer of ADR 0049. It writes what it did to a result file.
3. tidholdctl then runs again as the service account, as backups do (ADR 0050). This part reads the result file, prints
   the link and the import report, and copies the files the account owns into its home, with their dates. A file already
   there with the same size and date is skipped, so the command can run again after a stop. A different file of the same
   name is kept and listed, never overwritten. Names Tidhold refuses, links and files shared by another account are
   listed and skipped.

**Settings** live in `Tidhold:Migration` on both sides: the request file and the largest request on the server, the
request file and the time limit of one call to Nextcloud in tidholdctl.

## Alternatives Considered

### Read the data folder and the database of Nextcloud
- **Pros**: every account at once, no app passwords, fast for hundreds of gigabytes.
- **Cons**: needs a copy of the Docker volume and a client for MySQL, PostgreSQL or SQLite, and follows the internal
  schema of each Nextcloud version.
- **Why not**: the maintainer chose the network, which works however Nextcloud is hosted.

### Run the import inside the server, from the administration
- **Pros**: progress in the interface.
- **Cons**: the service may not leave the local network, and an app password would pass through the server's memory and
  requests.
- **Why not**: a migration is a one-off operation of the administrator, the job of tidholdctl.

### Let tidholdctl write the database
- **Pros**: no restart.
- **Cons**: a second writer of the schema, outside the checks of the server.
- **Why not**: ADR 0039 keeps the server the only writer of its database.

## Consequences

### Positive
- Works with any Nextcloud the machine can reach, without touching it.
- Running the command again finishes an interrupted copy and refreshes calendars and contacts without duplicates.
- Files are written by the service account, as uploads are.

### Negative
- One app password per account, which its owner creates in Nextcloud and should revoke afterwards.
- The server restarts once per imported account.
- Shares, public links, chat, versions and the trash of Nextcloud are not carried over.

### Risks
- The Nextcloud read may be hostile. tidholdctl refuses an account whose identifier differs from the name typed, ignores
  calendars and address books outside the same server's DAV, so the app password goes nowhere else, and caps what it reads:
  listings at `Tidhold:Migration:MaximumListingBytes`, each file at the size Nextcloud announced, folders at
  `Tidhold:Migration:MaximumFolderDepth`. The server reports the room the account's quota leaves, and the copy keeps within it.
- An account of the same name that already exists in Tidhold is filled. The guide asks to check it belongs to the same person.
- The service account receives the app password for the copy. A compromised service could read it, so the guide says to revoke
  it once the import is done.
- A Nextcloud on the Internet sends the files over its public address, slower than the local network.
