# ADR-0064: Updating with `tidholdctl update` alone

**Date**: 2026-12-27
**Status**: accepted
**Deciders**: maintainer

## Context

An update asked for two commands: download `get-tidhold.sh`, then run it. A copy left on the server still works, since the
script looks for the latest release itself, but it keeps its own defects: the one of 0.12.0 took the sandbox for
unavailable when it ran in a terminal. Downloading it again each time avoids that, at the cost of a command nobody
remembers. The release archive already ships the script, under `deploy/`.

## Decision

**`tidholdctl update` without an archive runs the script of the installed release.** The script finds the latest release,
downloads it, checks its signature and installs it, as before. It keeps the terminal, because it may ask about the Office
previews. When the latest release runs already, it checks the sandbox and the Office previews again (ADR 0051).

**The script then hands over to the one of the new release.** `tidholdctl` passes `--use-release-script`. Once the
signature and the checksum are good, and only then, the script starts the copy found in the archive, with the files
already downloaded. A fix to the script therefore helps the update that brings it. The new script is not given the option,
so it cannot hand over again.

**An older "latest" is refused first.** Before it downloads anything, the script asks the installed `tidholdctl` whether
the version may be installed. A signed but older release would otherwise put its service files in place before being
refused.

**The trust does not change.** The installed release was checked when it was installed, so its script and the key written
in it are trusted (ADR 0017). Without the option, the script never hands over: a copy downloaded from the repository may be
newer than the one of the release.

## Alternatives Considered

### Downloading and checking the release in C#, inside `tidholdctl`
- **Pros**: no shell script for updates.
- **Cons**: packages, the service files, the sandbox and LibreOffice would be handled in two places.
- **Why not**: the first installation needs the script anyway, before any `tidholdctl` exists.

### A copy of the script in `/usr/local/bin`
- **Pros**: the name people already know.
- **Cons**: a second file to keep in step with the release, and after a rollback the copy of another release.
- **Why not**: `tidholdctl` is on the PATH already and always comes from the current release.

## Consequences

### Positive
- One command to remember, the same for every release.
- `tidholdctl update <archive>` still installs without a network.

### Negative
- A server older than this release needs the script once more to get the command.

### Risks
- A defect of the first part of the script, up to the signature check, still concerns the installed release. Running the
  script from the repository remains possible, and the guide keeps it for the first installation.
