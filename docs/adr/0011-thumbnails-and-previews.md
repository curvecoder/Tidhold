# ADR-0011: Thumbnails with libvips, document previews with LibreOffice on demand

**Date**: 2026-12-19
**Status**: accepted. Images are decoded in a separate process since ADR 0018. Phones show documents inside Tidhold since
ADR 0058
**Deciders**: curvecoder, Claude

## Context

Users want to recognise photos at a glance and read documents on their phone without downloading them. The server runs
in a small LXC container: a burst of 500 uploaded photos must not exhaust memory. Image and office files are untrusted
input handed to native parsers, and stored files must never run in the application's origin (ADR 0008).

## Decision

- **Thumbnails** are made by libvips through NetVips, which shrinks JPEG, WebP and HEIF images while decoding and streams
  the others, so memory stays low whatever the photo size.
  - Only loaders on an allow-list (setting) are used: libvips picks the loader from the content, not the name, and a
    file whose loader is not listed is refused. libvips' untrusted loaders are blocked at start-up and its operation
    cache is off.
  - Files above a size or a pixel count (settings) are refused before decoding. The loader check, the pixel check and
    the thumbnail all read one open file, so a file replaced meanwhile cannot get past the checks. The default pixel
    limit (40 million) bounds one thumbnail to about 120 MB, the cost of formats libvips must decode whole.
  - A gate limits the thumbnails made at once and the requests waiting. Beyond that the server answers 503 with
    Retry-After and the interface keeps the file icon.
  - Thumbnails are WebP without metadata, cached on disk under a name derived from the full path, the size and the
    last write time and length of the source, so a changed file gets a new thumbnail. A background task trims the cache
    to a maximum size, least recently used first.
  - The route follows the same access rules as the download: the home or a share with at least the read right.
- **Document previews** are PDF.
  - A PDF file is shown as it is. An office document is converted by LibreOffice (`soffice --headless --convert-to pdf`)
    when the administrator sets its path. Without it, only PDF files have a preview.
  - Conversion runs one at a time (setting), with a time limit, in a temporary folder per conversion holding a copy of
    the document and a private profile that turns off macros, Java and link updates. LibreOffice gets none of the
    server's environment. A PDF above a size (setting) is dropped, no conversion starts when the disk is nearly full,
    and the cache is trimmed after each conversion. The result is cached like thumbnails.
  - The path of LibreOffice may name a sandboxing wrapper. `deploy/libreoffice/tidhold-soffice` runs it under
    bubblewrap with no network and only the conversion folder visible.
  - The preview is served inline only after checking that it starts with `%PDF-`, as `application/pdf` with nosniff and
    no-store: the browser's own PDF viewer shows it, and no stored file can be served as HTML.
- The interface asks the server which extensions have thumbnails and previews, so the lists stay settings.

## Alternatives Considered

### ImageSharp or SkiaSharp
- **Pros**: managed (ImageSharp) or already common (SkiaSharp).
- **Cons**: both decode the whole bitmap. A 50-megapixel photo costs about 200 MB.
- **Why not**: memory is the first constraint.

### Rendering PDF pages to images on the server
- **Pros**: no PDF viewer needed, works the same on every browser.
- **Cons**: needs a PDF renderer (PDFium or Poppler) in the process, another native parser of untrusted input.
- **Why not**: every current browser, mobile ones included, has a PDF viewer.

### Collabora or OnlyOffice
- **Pros**: editing and faithful rendering.
- **Cons**: a second server of 1 to 2 GB of memory.
- **Why not**: out of scope. WOPI stays an option (roadmap, optional).

## Consequences

### Positive
- Thumbnails cost a few MB per image at most, and the gate bounds the total.
- Without LibreOffice nothing breaks: office documents simply have no preview.

### Negative
- HEIC photos from iPhones have no thumbnail: the bundled libvips decodes AVIF but not HEVC.
- LibreOffice adds about 300 MB on disk and 100 to 200 MB of memory while it converts.

### Risks
- libvips and LibreOffice parse untrusted files: the allow-list, the size and pixel limits, the time limit and running
  conversions one at a time reduce the exposure. Keeping both up to date matters, and the operations guide says so.
- LibreOffice runs as the server's user unless the administrator installs the bubblewrap wrapper. Without it, a crafted
  document could still read files that user can read. The operations guide makes the wrapper the recommended setup for
  a server open to the Internet.
- The thumbnail and conversion gates are shared by all users: one account can keep them full, and others then get 503
  until it stops. A quota per user is left for later, since the server has few users.
