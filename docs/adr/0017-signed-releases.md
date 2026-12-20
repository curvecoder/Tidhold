# ADR-0017: Signed releases checked against a key installed once

**Date**: 2026-12-20
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

`tidholdctl update` runs as root and checked an archive only against `SHA256SUMS.txt` beside it (ADR 0012). Both files
come from the same place, so whoever can replace the archive can replace its checksum: the check catches a damaged
download, not a forged release. Tidhold will run on machines of other people, who update from downloads.

## Decision

- The maintainer holds one ECDSA P-256 key pair. The private key stays on the maintainer's machine
  (`~/.tidhold/release-signing.pem` or `TIDHOLD_SIGNING_KEY`), outside the repository; `*.pem` is ignored by Git.
  The public key is tracked as `deploy/release-signing.pub` and ships in every archive.
- `scripts/Publish-Server.ps1` signs `SHA256SUMS.txt` into `SHA256SUMS.txt.sig` (Base64 of a DER
  signature over SHA-256, the form `openssl dgst -verify` reads),
  then checks the signature with `deploy/release-signing.pub`, so a release no installation could check is never
  published. It stops before building if either key is missing.
- `deploy/install.sh` copies the public key to `/etc/tidhold/release-signing.pub` on the first installation and never
  replaces it. `tidholdctl update` checks the signature against that file (`Tidhold:Releases:SigningKeyFile`) before
  it checks the archive's checksum, and changes nothing when either fails.
- `deploy/get-tidhold.sh`, downloaded from the repository, carries the public key in its own text and checks the
  signature with `openssl` before it runs anything from the archive. This is the trust anchor of a first installation:
  `install.sh` comes from the archive it installs and cannot prove it genuine. A test checks that the key in the
  script is `deploy/release-signing.pub`. The manual installation checks the key by the fingerprint in the guide.
- `tidholdctl update` copies the archive, the checksums and the signature into a folder only root can open, and
  checks and extracts that copy only, so a file replaced in the download folder after the checks is never installed.
  It copies plain files only, never links or devices, and stops at `Tidhold:Releases:MaximumArchiveSize`, so a link
  to `/dev/zero` cannot fill the disk as root.
- `tidholdctl update` refuses a release older than the running one unless `--allow-downgrade` is given: after
  `prune`, an old signed release would otherwise install again with the flaws its successors fixed.
- The trusted key file must hold one PEM `PUBLIC KEY` block on the P-256 curve; a private key or another kind of key
  is refused with a message that names the setting.
- .NET's own ECDSA is used: no dependency, the same code on Windows, where releases are built, and Linux.

## Alternatives Considered

### GPG
- **Pros**: well known, keys can be published on servers.
- **Cons**: another program on the server and the build machine, keyring handling in scripts.
- **Why not**: the check runs inside tidholdctl, which already has what it needs.

### minisign or signify
- **Pros**: small, Ed25519, simple format.
- **Cons**: a native tool to ship or a library to add; .NET has no Ed25519 of its own.
- **Why not**: ECDSA P-256 gives the same guarantee with the platform's code.

### Sigstore (cosign keyless)
- **Pros**: no long-lived key to keep.
- **Cons**: needs a network service and an OpenID identity at signing and checking time.
- **Why not**: updates must work on a machine that only has the archive.

## Consequences

### Positive
- A release replaced on the download page, or between download and update, is refused.
- The key of an installation changes only when its administrator replaces the file.

### Negative
- A first installation is only as safe as the copy of `get-tidhold.sh` or of the fingerprint it uses: both come from
  the GitHub repository over HTTPS, so its account is part of what is trusted.
- The private key is stored unencrypted, protected by the maintainer's account only.
- Losing the private key means publishing a new public key that every administrator installs by hand.

### Risks
- A stolen private key signs forged releases. It must stay off the repository and be backed up offline.
