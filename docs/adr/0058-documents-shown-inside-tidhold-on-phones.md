# ADR 0058: Documents shown inside Tidhold on phones, with PDF.js

**Date**: 2026-12-26
**Status**: accepted. Replaces, for phones and installed apps, the browser's PDF viewer of ADR 0011
**Deciders**: maintainer, Claude

## Context

A preview opened in a new tab, where the browser's own PDF viewer showed it (ADR 0011). On a phone with Tidhold installed
(ADR 0035), the maintainer saw the preview of a `.docx` and of a `.pdf` answer 401. The likely cause is that the new tab
opens outside the app, in a window that does not have its session cookie. It was not reproduced: on an emulated Android 15
with Chrome 124, the installed app sends the cookie, but Android downloads the file instead of showing it. ADR 0011 also
assumed that every mobile browser has a PDF viewer.

## Decision

- Tidhold shows the pages itself, in a viewer over the files screen, when it runs as an installed app, when the main
  pointer is a finger, or when the browser says it has no PDF viewer. Elsewhere the preview still opens in a new tab: the
  viewer of a computer's browser searches, prints and selects text.
- The pages are drawn by **PDF.js** (`pdfjs-dist`, Apache-2.0), compiled into the interface and served by Tidhold. The
  request comes from the page of the app, so it carries the session, and the cookie stays `SameSite=Strict`.
- The legacy build is used, for phones whose browser is a few years old.
- The content security policy does not change. It forbids WebAssembly and `eval`, so PDF.js uses its image decoders
  written in JavaScript. The scripts, links and forms of a document do nothing: only its pages are drawn.
- Fonts, character maps and decoders are copied by the build into `assets/pdfjs-<version>/`. The version is in the name
  because browsers keep the files of `assets` for a year.
- An open viewer, for documents or for photos, has its own step in the browser history. The Back button of a phone closes it.
  Without that step, Back left the installed app.
- The service worker does not fetch the viewer in advance. A phone loads it the first time a document is opened.
- Only the parts of the file needed for the pages on screen are fetched, and pages far from the screen are dropped, which
  bounds the memory and the mobile data used.

## Alternatives Considered

### Relax the cookie to `SameSite=Lax`
- **Pros**: a one-word change.
- **Cons**: weakens the session for every request, and does nothing for browsers without a PDF viewer.
- **Why not**: the session cookie is a security boundary, and the problem is the window, not the cookie.

### A single-use address for the preview
- **Pros**: works in any window without a cookie.
- **Cons**: an address that opens a private document can end up in a history or a log.
- **Why not**: more risk, and still no viewer on some phones.

### Rendering the pages to images on the server
- **Pros**: nothing to load on the phone.
- **Cons**: a native PDF parser fed with untrusted files, and memory on a small server.
- **Why not**: same reasons as in ADR 0011. In PDF.js the parsing runs in the phone's browser, inside its sandbox.

## Consequences

### Positive
- Previews work the same on every phone, whatever its PDF viewer.

### Negative
- The release grows by about 5 MB on disk, and the first document opened on a phone loads about 2 MB.
- Text cannot be selected or searched in the viewer, and a screen reader only hears the page numbers. The download button
  gives the file.

- A file larger than 2 MB replaced while someone reads it can show damaged pages until it is opened again: PDF.js does not
  check that later parts come from the same version.

### Risks
- PDF.js parses untrusted files in the origin of Tidhold. The policy blocks `eval`, inline scripts and other origins, and
  `npm audit` in `verify.ps1` reports known flaws of the version in use.
