# ADR 0051: Sandbox probed under the service restrictions, and failed previews reported as failures

**Date**: 2026-12-23
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

On the maintainer's server, an unprivileged Proxmox container with nesting on, Office previews failed although
`get-tidhold.sh` had found the bubblewrap sandbox available. The script tested it as `tidhold` in a shell. Inside
`tidhold.service`, two restrictions stopped bubblewrap: `PrivateDevices=true` (it could not mount `/proc`) and
`RestrictSUIDSGID=true` (it could not open `/usr`). The other restrictions of the unit did not matter.

The failure was hard to find. The server answered `415 This file has no preview` as JSON in a new tab, as for a file type
it does not preview. The journal said only that LibreOffice made no PDF, because the error output of bubblewrap was
dropped. Running the script again changed nothing, since it stopped at "already installed: nothing to do".

## Decision

**The script probes the sandbox inside the service's restrictions.** It reads the restriction lines of
`tidhold.service` and its drop-ins, and starts with `systemd-run` the same bubblewrap call as the wrappers under them.
When it fails, it tries relaxing `PrivateDevices`, then `RestrictSUIDSGID`, then both, and writes the first set that
works to `tidhold.service.d/sandbox.conf`, with a comment that says why. When nothing needs relaxing, the drop-in is
removed. The test runs at each run of the script, so the drop-in follows the container.

**Running the script again repairs.** When the requested release is already running, nothing is downloaded, but the
sandbox and Office steps run again from the deploy folder of the installed release. Office previews set up by an
earlier run are kept without asking.

**A failed preview is a failure.** `DocumentPreviewer` returns `Failed` when the conversion fails or the disk is too
full. The endpoint answers `422 The preview could not be made`, or a translated HTML page when a browser opened the
preview. The reason, including the last lines LibreOffice or bubblewrap wrote to their error output, goes to the
journal and to `PreviewFailureRecord`, which the diagnostics show as the last failed preview.

**A backup destination that cannot be written is not a busy one.** The lock of the destination tells a lock held by
another run from a disk that refuses writes. A backup records the second as a failure with its reason. A restore goes on
from a read-only disk, since no backup can change it.

The script restarts the server once, after every drop-in is written, and not at all when an update changes none of them,
since `tidholdctl` has just started the new release (2026-12-28). Run again on the release already installed, it always
restarts, because it is then used as a repair.

## Alternatives Considered

### Ship the unit without PrivateDevices and RestrictSUIDSGID
- **Pros**: no probe, no drop-in.
- **Cons**: every server loses two restrictions, including those where the sandbox works with them.
- **Why not**: the probe keeps them wherever the container allows it.

### Run LibreOffice and the thumbnail process without bubblewrap when it fails in the service
- **Pros**: previews work everywhere.
- **Cons**: LibreOffice would read files as the Tidhold user, with network.
- **Why not**: Office previews stay off without a sandbox (ADR 0018). Thumbnails already run in a separate process
  without one, as before.

### Keep 415 for every refusal
- **Pros**: no change to the contract.
- **Cons**: a server fault looks like a file type Tidhold does not handle, and nobody looks further.
- **Why not**: the cause decides what to do, so the answer must name it.

## Consequences

### Positive
- The script sets up a sandbox that works where the server runs, and says which restrictions it relaxed.
- An administrator finds the cause of a failed preview in Administration, Diagnostics, without the journal.
- A read-only backup disk gives its real reason.

### Negative
- On containers that need it, the service runs with access to the real `/dev` and may run set-user-ID programs.
  bubblewrap still gives the converted document no device and no network.
- The script needs `systemd-run` for the probe. Without systemd (test containers), it falls back to the shell test.

### Risks
- A later version of systemd or bubblewrap may need another restriction relaxed. The script then reports that the
  sandbox does not start in the service, Office previews fail with that reason in the diagnostics, and the hardening
  guide says what to check.
