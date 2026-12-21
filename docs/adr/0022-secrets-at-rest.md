# ADR-0022: Second-factor secrets encrypted in the database, files left to disk encryption

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer

## Context

The database holds the authenticator keys and recovery codes of the second factor. Passwords are only hashes, but an
authenticator key generates valid codes: a copy of the database (a backup left on a shared disk, a stolen disk) would hand
them out. The question also came up of encrypting the users' files with a key per user, and the whole database as the
desktop application Cadran does. The server must read the files on its own, for public links opened by strangers, shares
read while the owner is away, thumbnails, previews and archives, so any key it uses has to sit on the same machine.

## Decision

The Identity user store encrypts the authenticator key and the recovery codes with ASP.NET Core Data Protection before
writing them, and decrypts them when reading. Encrypted values carry a `dp1:` prefix. At start, values an earlier version
wrote in clear are encrypted. The Data Protection keys stay in the data folder outside the database (ADR 0016). Files and
the rest of the database are not encrypted by Tidhold. The hardening guide shows how to encrypt the disk under Proxmox
(LUKS or ZFS native encryption), which covers files, database, keys and logs at once.

## Alternatives Considered

### Encrypt each user's files with a key of their own
- **Pros**: a file copied alone from the disk is unreadable.
- **Cons**: the keys live on the server for links, shares and previews, so whoever takes the server takes them. A lost key
  loses the files. Slower transfers, no range requests without block encryption, larger files.
- **Why not**: it protects against the same theft as disk encryption, at a much higher cost and risk.

### Encrypt the whole database (SQLite3MC)
- **Pros**: nothing readable in a copy of the database file.
- **Cons**: the key sits beside the database on a server. Changes the file format, the backups and the tools that open it.
- **Why not**: Cadran keeps its key in the Windows account. A server has no such place. Encrypting the secrets that matter
  gives the useful part.

## Consequences

### Positive
- A copy of the database alone, without the data folder's keys, does not give away second factors.
- Disk encryption covers what the server cannot protect on its own, without code in Tidhold.

### Negative
- Losing the Data Protection keys makes the authenticator apps unusable. Users sign in with a recovery code and set it up
  again. The keys are in the data folder, which the backups already copy.

### Risks
- A copy of the whole data folder holds both the database and the keys: only disk encryption and backups out of reach of
  the server protect against that.
