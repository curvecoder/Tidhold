# ADR 0060: Packages and updates of Tidhold Sync, with Velopack and our own signature

**Date**: 2026-12-26
**Status**: accepted. Extends ADR 0017 to Tidhold Sync
**Deciders**: maintainer, Claude

## Context

Tidhold Sync (ADR 0059) must be installed and updated by people who are not administrators of their computer, on Windows
and on Linux, without any paid service or certificate. It handles all the files of a user, so an update that someone else
could forge would be the worst flaw it could have.

## Decision

- **Velopack** (MIT) builds an installer for Windows and an AppImage for Linux, both per user, and both on the Windows
  machine that builds the releases. `scripts/Publish-Sync.ps1` runs it. The service without a window is a plain archive.
- **One signed list.** The packages are in the release of the server, in the same `SHA256SUMS.txt`, signed by the key of
  ADR 0017. Velopack itself checks a digest from a list nobody signed, so `SignedUpdateSource` replaces its source: it
  checks the signature of `SHA256SUMS.txt`, then the digest of the list of packages, then the SHA-256 of the package. The
  public key is embedded in the program.
- **Older versions are refused**, so an old signed release cannot bring its flaws back.
- **Nothing is installed without the user.** The application looks for an update once a day and downloads it. A button
  installs it. The synchronisation ends first, because a stop in the middle is treated as a power cut.
- **On Linux, Tidhold Sync replaces the AppImage itself.** Velopack keeps its packages in `/var/tmp`, where another user of
  the computer could change one after the check. They are kept in a folder only the user can open, and the new file takes
  the place of the old one in one rename.
- **Uninstalling on Windows** removes the start with the session. The state of the link and the files stay.

## Alternatives Considered

### Our own installer and updater
- **Pros**: no dependency.
- **Cons**: replacing a running program on Windows, shortcuts, the uninstall entry, and all the tests of these.
- **Why not**: Velopack does it, and only the part that decides what to trust needs to be ours.

### Flatpak, MSIX or the stores
- **Pros**: updates by the system.
- **Cons**: MSIX needs a certificate, a store needs an account with an identity, and Flatpak limits access to folders.
- **Why not**: the project stays free of charge and its maintainer anonymous.

### Letting the server give the updates
- **Pros**: the computer contacts no one but the user's server.
- **Cons**: the server would have to download and keep about 150 MB of packages per release.
- **Why not**: the search on GitHub can be turned off, and the address changed.

## Consequences

### Positive
- One command builds everything, and one signature covers the server and the client.
- A mirror can serve the updates, since what it gives is checked anyway.

### Negative
- Windows warns before the first start, for lack of a paid certificate.
- The AppImage needs FUSE, which some distributions no longer install.
- An update downloads the whole package, about 65 MB.

### Risks
- The signing key covers one more program. Losing it would mean a new installation by hand everywhere.
- A mirror that keeps serving an old signed list hides the new versions. The settings then say that the version is the last
  one. With the usual address, only GitHub could do it.
- Velopack writes its own journal in `/tmp` on Linux. It holds paths, never a password.
