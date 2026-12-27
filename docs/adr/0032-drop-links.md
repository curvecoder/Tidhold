# ADR-0032: Drop links, and link pages in the visitor's language

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

A family member often needs files from someone without an account: the photos of a party, scanned papers. Public links
(ADR 0010) only let visitors read. The link pages were also the last pages the server wrote in English only (ADR 0031).

## Decision

A public link to a folder may be a drop link (`IsDrop`). Its page shows a form to send files and nothing of the folder:
no listing, no download, no archive. The visitor posts the files to `/s/{token}/drop` as `multipart/form-data`. Every file is
staged in the location's `.uploads` folder first. None is placed unless all fit the link's amount (`DropLimitBytes`, at most
`PublicLinks:MaximumDropMegabytes`), the owner's quota and the free space. The bytes are counted on the link in one
conditional `UPDATE` before the files are placed, so two sends at once cannot both use its last room. A taken name is never
replaced: the file gets a numbered name (`photo (2).jpg`), and the receipt lists only the names the visitor sent, so it does
not reveal what the folder holds. The route has no anti-forgery token, like the password form: it refuses posts whose
`Sec-Fetch-Site` or `Origin` name another site, and it needs the link's password when the link has one.

Link pages take their language from `Accept-Language`, through the server texts of ADR 0031. Every text of a page goes
through one call (`LinkPageText.T`) that the architecture test checks.

## Alternatives Considered

### A separate kind of share for guests
- **Pros**: could give a guest a page to manage what they sent.
- **Cons**: guest accounts, sign-in and a new screen for a one-time need.
- **Why not**: a link with an expiry, an amount and an optional password covers the need.

### Sending with the interface's upload code (script on the page)
- **Pros**: progress bar, several files in parallel.
- **Cons**: link pages carry no script (ADR 0010), which keeps their attack surface small.
- **Why not**: a plain form works on every phone and keeps the pages without script.

## Consequences

### Positive
- Files can be collected without accounts, within an amount the owner chose.
- A refused send leaves nothing in the folder.

### Negative
- No progress bar on the visitor's page. A large send shows only the browser's own indicator.
- The bytes of a send that fails after counting (no free numbered name) stay counted on the link.

### Risks
- A drop link is a way for strangers to write to the server: it expires, has an amount, counts against the owner's quota and
  can be revoked at once. Its files land in the owner's folder like any other upload.

## Note (T70)

When a file cannot be placed after others were, the link gets back the room of the files that were not.
