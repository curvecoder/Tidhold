# ADR 0033: Photos, videos and music shown in the browser

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Families mostly keep photos and videos. Until now every file was sent as an opaque attachment (`application/octet-stream`,
ADR 0008), so that nothing stored could run in Tidhold's origin: a photo could only be downloaded, a video could not be
watched on a phone without saving it first, and a public link to a holiday folder showed a list of names.

## Decision

A file is sent inline, with its own content type, only when its extension is listed in `Tidhold:MediaTypes`, and that
setting accepts only `image/`, `video/` and `audio/` types, never SVG: the server refuses to start otherwise. These
responses keep the security headers of every response (`X-Content-Type-Options: nosniff`, the content security policy),
allow ranges so that a video can be sought, and are marked `private` (`no-store` through a public link, whose address
holds the token).

- `GET /api/files/media` serves them to signed-in users, with the same access rules as the download.
- `GET /s/{token}/media` serves them through a folder or file link, and `GET /s/{token}/thumbnail` gives the thumbnails
  of its photos, but only for links without a download limit: played in ranges, a video would otherwise be read in full
  without being counted, and photos seen without. A drop link offers neither.
- A thumbnail that fails is remembered next to the cache until the file changes, so that a visitor asking for it in a
  loop cannot keep the thumbnail process busy for everyone.
- The interface has a gallery view of a folder (remembered by the browser) and a full-screen viewer that moves through
  the folder's photos, videos and music with the arrow keys, buttons or a swipe. Public pages stay without script: a
  thumbnail before each photo, and a link that opens the file in the browser.

## Alternatives Considered

### Serve every file inline with a sniffed type

- **Pros**: any file opens in the browser.
- **Cons**: HTML, SVG or a file named `.jpg` holding a page would run in the origin and could act with the user's
  session.
- **Why not**: the allow-list of passive types, with nosniff, keeps the rule of ADR 0008 for everything else.

### Serve media from a separate origin

- **Pros**: even a mistake in the list could not reach the session.
- **Cons**: a second host name, certificate and proxy rule for every installation.
- **Why not**: too much to ask of a home server. The list refuses the only image type that runs script (SVG).

## Consequences

### Positive

- Photos and videos are seen, not just downloaded, on a phone as on a computer, and through public links.

### Negative

- A public link with a download limit still offers only downloads.
- Formats the browser cannot play (HEIC photos, some videos) open as a failed image or video. They can still be
  downloaded from the viewer.

### Risks

- An administrator adding a type that a browser runs: only `image/`, `video/` and `audio/` are accepted, and SVG is
  refused, at start-up.
