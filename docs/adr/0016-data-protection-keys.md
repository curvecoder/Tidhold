# ADR-0016: Data Protection keys in the data folder, under a fixed application name

**Date**: 2026-12-20
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

ASP.NET Core Data Protection encrypts the sign-in cookies, the anti-forgery tokens, the password reset and invitation
tokens, and the cookie that unlocks a public link with a password. Until T12 Tidhold left its configuration to the
defaults: keys in the home folder of the service account, isolated by the application's content root. Each release
runs from its own folder (`/opt/tidhold/releases/<version>/server`, ADR 0012), so every update and every rollback
changed the isolation, signed every user out and voided the account links already sent. A test that protects a value
with one release folder and reads it with another reproduced it.

## Decision

- The application name is fixed to `Tidhold` in code. It is an invariant: changing it voids every protected value, so
  it is not a setting.
- The keys are written to `keys` under the data folder, or to `Tidhold:DataProtection:KeysDirectory`. They follow the
  data folder: same disk, same backups, readable by the service account only (`/var/lib/tidhold` is `750`, the unit
  sets `UMask=0027`).
- The start stops, naming the setting, when `KeysDirectory` is not an absolute path or the folder cannot be created
  and written, or, on Linux, when other accounts can open it. Otherwise the server would pass its health checks and then
  refuse every sign-in, or leave unencrypted keys readable by other accounts.
- The key files are not encrypted at rest. On Linux, ASP.NET Core has no system key store; encrypting them with a
  certificate kept on the same disk would protect nothing more.

## Alternatives Considered

### A stable content root (a `current` link)
- **Pros**: no code change.
- **Cons**: the isolation would still depend on a path, and moving the installation would sign everyone out.
- **Why not**: the application name is the documented way to share keys between deployments.

### Keys in the database
- **Pros**: one file to back up.
- **Cons**: a restored database brings back old keys; Entity Framework Core storage needs another package and table.
- **Why not**: the data folder is already backed up as a whole.

## Consequences

### Positive
- Sessions and links outlive restarts, updates and rollbacks.
- Backups of the data folder carry the keys.

### Negative
- Someone who can read the data folder can forge sessions. They could already read every file.

### Risks
- Losing the keys signs everyone out and voids the links sent; nothing else is lost.
