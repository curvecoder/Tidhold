# ADR-0012: A release control tool and a version file instead of a link

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

ADR 0004 places releases side by side under `releases/<version>/` and switches the active one atomically, with a health
check and an automatic return to the previous release. Someone has to run these steps, the same way on every server, and
they must be tested like the rest of the code. Symbolic links, the usual pointer, cannot be created on Windows without
administrator rights, where the tests run.

## Decision

- A console tool, `tidholdctl`, shipped in every release archive, runs the operations: `update`, `rollback`, `status`
  and `prune`. `update` also installs the first release. `deploy/install.sh` in the archive only prepares the machine
  (account, folders, service unit, settings under `/etc/tidhold`) and then calls it. Its logic is tested with fakes for the service manager and the network.
- The active release is named in a text file, `current-release`, next to `releases/`. The previous one in
  `previous-release`. Both are replaced atomically (write a temporary file, then rename). The service starts
  `bin/tidhold-start`, which runs the server of the release named in `current-release`.
- An archive carries a `release.json` with its version. The tool trusts that file, not the archive name. The archive
  must match its line in `SHA256SUMS.txt` before anything is extracted, and extraction refuses entries outside the
  release folder.
- `update` extracts the new release, switches `current-release`, restarts the service with a command from its settings
  (`systemctl restart tidhold` by default), waits for `/health/ready`, then runs smoke checks: the interface answers,
  the API refuses an anonymous call with 401, and an unknown public link gives 404. On any failure it switches back and
  restarts the previous release.
- `rollback` switches to the previous release and checks it the same way. The database is not restored by default,
  since migrations follow expand then contract (ADR 0004). `rollback --restore-database` stops the service and puts back
  the backup the server wrote before its last migration.
- The administrator's settings live outside the releases, in `/etc/tidhold/tidhold.json` and
  `/etc/tidhold/tidholdctl.json`, named by the `TIDHOLD_SETTINGS` and `TIDHOLDCTL_SETTINGS` environment variables, so
  that an update never replaces them.
- The tool reads its settings from `tidholdctl.json` next to it, with the same rules as the server: every value a
  setting, validated at start, documented in the configuration reference.

## Alternatives Considered

### Symbolic link `current`
- **Pros**: the usual layout. `ls -l` shows the active release.
- **Cons**: cannot be created in tests on Windows without administrator rights.
- **Why not**: a one-line text file is as atomic to replace, as easy to read (`cat current-release`) and testable
  everywhere.

### Shell scripts
- **Pros**: nothing to build. Familiar to administrators.
- **Cons**: hard to test from the Windows pipeline. Checksum, archive and HTTP checks are awkward and error prone.
- **Why not**: the update and the rollback are the operations that must never fail silently.

### Update command inside the server
- **Pros**: one executable.
- **Cons**: the server would restart itself, and a broken new server could not roll itself back.
- **Why not**: the tool must work when the server does not.

## Consequences

### Positive
- One command for each operation, the same on every server, covered by the test suite.
- The files under the installation folder tell the state: `current-release`, `previous-release`, `releases/`.

### Negative
- Each release carries the tool, about the size of a second self-contained .NET program.

### Risks
- `SHA256SUMS.txt` comes from the same place as the archive: it detects a damaged download, not a forged release.
  Releases are now signed: see ADR 0017.
- The tool runs as root to restart the service. It only reads archives the administrator gives it and writes under the
  installation folder. The archive is read twice (checksum, then extraction): it must sit in a folder only root can
  write, as the installation guide does.
- `rollback --restore-database` writes, as root, into the data folder that the server's account owns. It refuses any
  link among the paths it touches, after stopping the service so that nothing can plant one in between, and its
  service commands must be given by full path so that the current folder is never searched.

## Note (T69)

A database restore that fails puts the previous database back with its log, and says so. The server never starts on half a database.
