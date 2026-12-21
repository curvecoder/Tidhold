# ADR-0008: File storage layout, path rules and the single access point

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T3 puts user files on disk (ADR 0003). The server is exposed on the Internet, every path in a request comes from a client,
files can be several gigabytes, and the administrator must be able to add disks and later move users between them (T9). The
server runs on Linux in production and on Windows for development, and a location may sit on a network share.

## Decision

- **Locations.** A storage location is a folder declared by an administrator (absolute path, writable, overlapping no other
  location, not containing the data directory). The first location, `Default`, is created on first use in a folder of the data
  directory. Inside a location, Tidhold owns three folders: `homes/<user id>` (one per user, created on first use),
  `.uploads` (files being received) and `deleted` (homes of deleted accounts, kept until an administrator removes them).
- **Paths.** Every path from a client is parsed into a `RelativePath` value: segments separated by `/`, composed Unicode form,
  no empty, `.` or `..` segment, no control character, no `\`, no `:` on Windows, at most 255 bytes per name and a configured
  total length. With portable names on (the default), names that Windows or SMB shares refuse are refused everywhere
  (`* ? " < > |`, a final dot or space, device names such as `CON`), so that data can move to any disk.
- **One access point.** `FileAccessPolicy` is the only code that turns a user, a space and a relative path into a full path.
  It checks the right to the space (in T3, only the user's own home), the location's availability, that the full path stays
  under the space's root, and that no existing component of the path is a link, which could lead outside the root.
- **Transfers.** Uploads stream into `.uploads` on the same disk, then move into place in one rename, so a reader never sees a
  partial file and an interrupted upload leaves nothing in the home. Leftovers are removed at start. The upload size has a
  configured ceiling and is checked against the free space before writing. Downloads stream from disk with range support,
  always as `application/octet-stream` attachments, so a stored HTML or SVG file never runs in the application's origin.

## Notes from lot T3

- Routes: `GET /api/files/list`, `POST /api/files/folders`, `GET` and `PUT /api/files/content`, `POST /api/files/move`
  (rename and move) and `DELETE /api/files`, with the path in the `path` query parameter or the JSON body.
- Deleting is permanent and recursive. A recursive delete removes links found inside without following them. A recycle bin is
  not built yet. When the file system refuses an item (a file held open, a missing permission), the delete stops there and
  answers 409 saying that part of the folder may be gone. A refused move changes nothing and answers 409 too.
- A listing leaves out names not in composed form (NFC): paths are composed on the way in, so such a name would lead to
  another entry, or to none.
- Known limits, for the recycle bin lot: a delete runs on the request and is not cancelled when the client leaves, so a huge
  tree keeps a thread busy until it is gone. Moving it into a trash folder and emptying that in the background removes both.
  The listing bound limits the answer, not the work: every entry is still read and sorted.
- On Linux, `Directory.Move` checks that the target is free, then renames. `rename` replaces an empty folder created in
  between, so such a race loses at most an empty folder. On file systems without hard links (SMB shares, exFAT) .NET moves a
  file the same way. Storage locations on such file systems carry that limit.
- A listing leaves out links and names the rules refuse, since neither can be opened through Tidhold, and returns at most
  `Tidhold:Files:MaximumListingEntries` entries with a `truncated` flag.
- An upload is refused with 507 when it would leave less free space than `Tidhold:Storage:MinimumFreeSpaceMegabytes`, the
  threshold of the readiness check.
- A storage location cannot be the root of a disk, a Linux system folder, or overlap the application, its web root, the data
  directory or another location: files there could be served without sign-in or damage the server.
- Uploads keep the readiness threshold of free space: checked before writing, then again every
  `Tidhold:Files:FreeSpaceCheckBytes` while the body arrives. One user runs at most
  `Tidhold:Files:MaximumConcurrentUploadsPerUser` uploads at once. Per-user quotas are not built yet.
- Left for later lots: paths compare case-sensitively, so shares (T5)
  must not grant access by comparing path strings on a disk that ignores case. A rename refused by a file held open on Windows
  answers 409.
- The link check runs before each use. A link created on the server between the check and the use is not caught. Only someone
  with a shell on the server can create one, and Tidhold itself never does.

## Alternatives Considered

### Paths as plain strings checked with `Path.GetFullPath`
- **Pros**: less code.
- **Cons**: the check must be repeated at every call site. One forgotten call is a traversal.
- **Why not**: a value that cannot hold `..` and one function that resolves it make the rule impossible to skip.

### Write uploads directly at their final path
- **Pros**: no rename.
- **Cons**: readers and listings see partial files. An interrupted upload leaves a truncated file over a good one.
- **Why not**: the rename is atomic on one disk and costs nothing.

### Serve files inline with their own content type
- **Pros**: a browser displays images and PDFs directly.
- **Cons**: an uploaded HTML or SVG file would run scripts in the application's origin, with the user's session.
- **Why not**: previews (T7) will be generated server-side. Raw content is always an attachment.

## Folder archives (2026-12-20)

A folder is downloaded as one zip archive (`GET /api/files/archive`, `GET /s/{token}/archive`), written while it is sent:
nothing is kept in memory or on disk, so a folder of any size costs the same. The archive holds what the listing shows:
links and names the rules refuse are left out. `ZipArchive` writes its headers synchronously, which the server refuses on a
response. A small write-only stream keeps those writes and sends them asynchronously rather than letting a download block a
thread. A file deleted or locked after the folder was read is left out and logged, since the response can no longer fail.
Through a public link the archive counts as one download.

## Consequences

### Positive
- Traversal, link escapes and partial files are ruled out in one place, which the tests target directly.
- Homes are a location plus a relative folder: moving a user (T9) changes one row.

### Negative
- Portable names refuse a few characters Linux would accept. An administrator can turn the rule off.
- Nginx Proxy Manager must be told to accept and stream large bodies (`client_max_body_size`, `proxy_request_buffering`).
