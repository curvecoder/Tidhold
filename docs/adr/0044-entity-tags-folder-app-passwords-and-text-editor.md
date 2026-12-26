# ADR 0044: Entity tags and conditional writes, app passwords limited to one folder, and a text editor

**Date**: 2026-12-22
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Lot T39 makes WebDAV fit for two everyday uses: a KeePass database kept in sync between a computer and phones, and
Office documents opened and saved from a computer.

A KeePass database is one encrypted file that several devices rewrite. Until now a WebDAV `PUT` replaced the file
whatever had happened to it since the device read it. Two devices saving in turn silently lost the first one's changes,
recoverable only from the versions (ADR 0028). Clients such as KeePass apps and office programs can protect themselves
when the server gives each file an entity tag and honours `If-Match`, but Tidhold sent a weak tag built from the
modification time only, and ignored the precondition headers.

An app password opened the whole account (ADR 0027). A phone that only needs a password database then holds a key to
every file, and to every folder shared with the account.

Finally, small text and Markdown files (notes, lists, configuration) could only be downloaded, edited elsewhere and
uploaded again, with the same risk of overwriting a newer version.

## Decision

**One strong tag for every route.** `FileEntityTag` writes `"<modification ticks>-<length>"`, both in hexadecimal, for
a file, and the same with a length of zero for a folder. WebDAV `GET`, `HEAD` and `PROPFIND` (`getetag`), the download
of the files API, the previews and the response of an upload all use it, so a tag read on one route can be sent back on
another. Every upload writes a new staged file and moves it in place (ADR 0028), so the modification time changes on
every write, and the length is in the tag too. The responses that carry the tag of a file's content, the download and
the upload, send `Cache-Control: no-transform`, so that no proxy rewrites bytes the tag names.

**Preconditions on every write.** `WritePreconditions` reads `If-Match` and `If-None-Match` as RFC 9110 defines them.
`If-Match` compares strongly and fails when the entry does not exist. `If-None-Match` compares weakly, and `*` fails when
the entry exists. A header that does not parse refuses the write, since a client that sent one expected protection. A
failed precondition answers `412` with a problem text that the server translates (ADR 0031). WebDAV `PUT`, `DELETE`,
`MOVE` and `COPY` check them on the source, and the files API upload checks them on the target. The upload checks them
a second time after it takes the file's replacement gate (ADR 0028), so two clients sending the same tag at the same
moment cannot both win. A WebDAV `DELETE` takes the same gate around its check and the delete, so a replace cannot
slip between them. A folder's tag changes with its own entries only, not with the files deeper down, so a folder
answers `412` to any `If-Match` but `*`: a tag read on a folder would otherwise let a client delete or move content it
never saw. Locks (ADR 0029) are checked as before and keep precedence: a locked file answers `423` even to
the right tag. A refused write keeps no version and changes nothing.

**A folder on the app password.** `AppPassword.Folder` (nullable, 4096 characters at most, migration
`AppPasswordFolder`) holds a home-relative folder. Existing passwords have none and keep full access. At creation,
`AppPasswordFolderResolver` parses the requested path with `RelativePath`, then authorizes it with `FileAccessPolicy`,
the same resolution every file route uses, which refuses `..`, encoded separators, links and reparse points below the
home. It must name an existing folder. The root means no limit. A limited password does not see the quota properties
of `PROPFIND`, which describe the whole account.

The authentication handler adds a `tidhold:dav-folder` claim. An endpoint filter on `/dav/` then sets the request's
space to `FileSpace.HomeFolder(folder)`, a home space whose root is that folder. `FileAccessPolicy` starts its
resolution from `space.Folder` instead of the home root, so every check of containment, links and existence applies to
the folder exactly as it applies to the home, and hrefs, locks, versions and trash are computed from it. Nothing outside
the folder can be named: `..` is refused by `RelativePath` before any resolution. Another filter answers `404` to the
whole of `/dav-shares/` for a limited password, since shares are outside every folder of the home.

The account page picks the limit in the folder chooser of the Files screen instead of a typed path (2026-12-26). Files
are listed too. Picking one limits the password to the folder that holds it, never to the file alone: KeePass saves by
writing a temporary file beside the database, then deleting and renaming, which a password for one file would refuse.
The page then shows the full address of the file.

A move or rename of the folder, or of a folder above it, rewrites the passwords that point into it, in the same pass that
follows shares and links (`HomePathFollower`). When the folder, or a folder above it, is deleted, or replaced by a move
with overwrite, the same pass that forgets shares and links sets `FolderDetached` on the passwords inside (same
migration). A detached password answers `404` to every request, even when a folder appears again at the same path, since
that folder was never given to the device. The Account screen shows it as detached, and the user revokes it and makes a
new one. Restoring the folder from the trash does not attach the passwords again: the trash keeps no link to them, and a
new password is one step.

**A text editor in the browser.** `GET /api/files/editor` (cookie only) returns the extensions the editor opens and the
largest size, from `Tidhold:TextEditor:Extensions` and `MaximumBytes` (1 MiB). The files screen shows **Edit** on a file
that matches. The editor reads the file with its tag, refuses content that is not UTF-8 or holds a zero byte, and saves
with `If-Match`. It keeps the byte order mark and the line breaks of the file, since a text area gives `\n` only. On a
`412` the user chooses: reload the newer version and lose their changes, or keep their text, in which case the editor
takes the new tag and the next save replaces the newer version, which stays among the versions. The editor refuses to
save without a strong tag, which a proxy could strip, and asks the user to reload the file. It saves through the
generic upload route, so `MaximumBytes` limits what the interface opens, not what the server accepts.

**Markdown without HTML.** The preview uses a small parser of our own (`web/src/lib/markdown.ts`) that reads headings,
paragraphs, lists, quotes, fenced code, rules, emphasis, inline code and links into a tree. Svelte draws that tree with
its own elements, never with `{@html}`, so HTML in the file is shown as text. A link keeps an `http`, `https` or
`mailto` address only, and opens in a new tab with `rel="noopener noreferrer"`. Images are not loaded: the CSP allows no
external source, and an image of the user's own files would need a route of its own. The parser reads each line in
linear time: it remembers where each mark comes next and matches every parenthesis in one pass, and a link address
longer than 2,000 characters stays text. A mebibyte of `[` or `**` reads in well under a second. The preview is drawn
only in its own mode, where the text area is hidden, so typing never parses again.

**A real WebDAV client in the tests.** `scripts/Test-WebDavClient.ps1` runs rclone, in its official Docker image,
against a throwaway server limited to 1 CPU and 512 MB: upload, listing, reading, renaming, deleting to the trash, a
50 MB round trip with the same SHA-256, a folder-limited password that sees only its folder and is refused outside it,
stale `If-Match` writes and deletes refused with `412`, and a detached password after its folder is deleted. It needs
Docker and stays outside `verify.ps1`, like the install test. rclone sends no `If-Match` on its own. Given one through
`--header-upload`, it retries the refused `PUT` and then sends an unconditional `DELETE` to clean up, which moves the
newer file to the trash. The protection therefore depends on the client: KeePass clients that check the file before
saving are covered, a plain sync tool is not. Integration tests drive the same requests (two devices, a stale
`If-Match`, `If-None-Match: *`, a lock, `MOVE` and `COPY`), and end-to-end tests cover the editor and a limited app
password.

## Alternatives Considered

### A content hash as the tag

- **Pros**: the tag would change if and only if the bytes change, even when the modification time keeps its value.
- **Cons**: computing it reads the whole file on every `PROPFIND` of a folder, or needs a stored hash kept in step with
  every write, including writes the server does not see.
- **Why not**: the time and length are already read for every listing. Each write publishes a new file, so its time
  changes. The remaining risk is noted below.

### A separate root URL per limited password

- **Pros**: the device would see the real path of the folder.
- **Cons**: a second family of routes, and hrefs that differ between passwords of the same account.
- **Why not**: making the folder the root of `/dav/` reuses every WebDAV route as it is, and keeps the device unaware of
  the rest of the home.

### A Markdown library from npm

- **Pros**: full CommonMark, tables and footnotes.
- **Cons**: the maintained libraries produce HTML strings, which the interface would have to sanitize and insert with
  `{@html}`, the one place the CSP and Svelte's escaping no longer protect. A new dependency is also a new supply chain.
- **Why not**: the preview needs the common subset only, and a tree drawn by Svelte cannot carry markup.

## Consequences

### Positive

- A device that sends `If-Match` can no longer overwrite a change made elsewhere, over WebDAV or the files API.
- A phone holds a password that opens its own folder only, and cannot reach the shares.
- Small text files are edited in the browser without the risk of overwriting a newer version.

### Negative

- The tag depends on the modification time. On a file system with coarse timestamps, two writes of the same length
  within the same tick would carry the same tag. Tidhold writes each version as a new file, which makes this unlikely,
  not impossible.
- The `If` header of RFC 4918 is read for lock tokens only (ADR 0029). Entity tags given in an `If` header are not
  checked. Clients that use `If-Match`, as most do, are protected.
- A client that sends no precondition still replaces the file. Its earlier content stays among the versions.
- The editor's size limit is a limit of the interface. The download route itself serves files of any size.

### Risks

- A password detached by mistake, for example by a folder deleted and restored at once, has to be made again.
- A client that sends a tag in another form is refused with `412` rather than allowed, which is the safe side. rclone,
  the real client of the tests, sends no tag on its own.
