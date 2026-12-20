# ADR-0018: Thumbnails made in a separate, sandboxed process

**Date**: 2026-12-20
**Status**: accepted
**Deciders**: curvecoder, Claude

## Context

ADR 0011 decoded images with libvips inside the server. Image decoders (libjpeg, libpng, libwebp, libheif, libtiff) are
native code fed with files any user can upload, and flaws in them are found every year, now faster with tools that
search for them automatically. A flaw exploited inside the server reaches its memory: sessions, the Data Protection keys,
every user's files. LibreOffice already runs apart, under bubblewrap.

## Decision

- The server starts its own program with `--make-thumbnail <folder>` for each thumbnail. The folder, under the preview
  cache, holds a copy of the image (at most `SourceMaximumBytes`, also when the file grows during the copy) and the
  request (size, quality, pixel limit, allowed loaders, threads). The process applies the same checks as before
  (loader allow-list, untrusted loaders blocked, pixel count before decoding), writes the WebP and answers with its exit
  code; the server moves the thumbnail into the cache and removes the folder.
- What a sandboxed process leaves is hostile, for thumbnails and LibreOffice alike: a process taken over by a crafted
  file could leave a link to the database or a named pipe in place of its output. The wrappers remove every entry that is
  not a regular file or a folder once the sandbox has exited. The server then copies the output into a file it creates,
  refusing links, empty files (a pipe reports no length) and files over `OutputMaximumBytes`, and checks its signature
  (WebP or PDF) before the copy enters the cache. Errors of the thumbnail process go to a file of the folder, read the
  same way. The LibreOffice sandbox sees only `/etc/fonts`, `/etc/libreoffice` and the library cache of `/etc`.
- Work folders left by a stopped server are removed at start.
- The process gets none of the server's environment, no diagnostics socket, and a time limit (`Timeout`) after which it
  is killed with its children.
- `SandboxCommand` names a wrapper that runs the process inside a sandbox. `deploy/thumbnails/tidhold-thumbnail` uses
  bubblewrap: no network, no other process visible, `/usr` and the server folder read-only, and of the data only the
  work folder. `get-tidhold.sh` installs it when bubblewrap can create a sandbox on the machine.
- The same program in another mode, rather than a second program: the release stays one self-contained server, and
  tests reach the process through the server's own build output.
- LibreOffice and the thumbnail process share one runner for the time limit and the error output.

## Alternatives Considered

### Keep libvips in the server, hardened by settings only
- **Pros**: no process start per thumbnail.
- **Cons**: one decoder flaw exposes the whole server.
- **Why not**: thumbnails are made once per file and cached, so a process start (about 0.1 s) is cheap next to the risk.

### A second program for thumbnails in the release
- **Pros**: a smaller process, without the web host.
- **Cons**: a second self-contained runtime in the archive, or two programs sharing one runtime folder, which the
  packaging would have to keep in step.
- **Why not**: the thumbnail mode never builds the web host, so the extra code loaded is small.

### A long-running thumbnail process fed by a queue
- **Pros**: no start per image.
- **Cons**: one image could leave state behind for the next one, and a crash loses the queue.
- **Why not**: one process per image keeps images apart from each other as well.

## Consequences

### Positive
- A crafted image reaches, at worst, a process that sees one copied image and cannot use the network.
- The time limit now also stops a decoder caught in a loop.

### Negative
- Each thumbnail copies its image once more on disk and starts a process.
- Without bubblewrap (an unprivileged container without nesting), the process is apart from the server but not
  sandboxed: it runs as the service account, under the restrictions of the systemd unit.

### Risks
- A sandbox that cannot start makes every thumbnail fail, logged as a warning; `get-tidhold.sh` sets the wrapper only
  after checking that bubblewrap works, and the hardening guide says how to check it later.
