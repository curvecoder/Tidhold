# ADR-0010: Public links

**Date**: 2026-12-19
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Sending a file or a folder to someone without an account is a core use (ADR 0005). The link is the only credential, it
is pasted in mails and chats, and the pages it opens are reachable by anyone on the Internet. ADR 0005 already requires
at least 128 random bits, a mandatory expiry, an optional password and download limit, and immediate revocation.

## Decision

- A link points at a file or a folder of the creator's own home. Links through a share are left for later: the share's
  owner would not know their data is public.
- The token has 256 random bits and only its SHA-256 hash is stored, as for account links (ADR 0006): a copy of the
  database opens nothing. The full link is shown once, when it is created; the owner creates another to send it again.
- Every link has an expiry, chosen at creation within a maximum lifetime (settings), stored in UTC. The password, when set, is hashed
  with the Identity password hasher and cannot be changed: a new password means a new link. The download limit counts
  file downloads; range requests are refused on public links so that a download cannot be split to escape the count.
- Pages are rendered by the server as plain HTML without script, under the same CSP, with `Cache-Control: no-store`,
  `Referrer-Policy: no-referrer` and `X-Robots-Tag: noindex`. Routes: `GET /s/{token}` (page, folder browsing with
  `?path=`), `GET /s/{token}/download?path=`, `POST /s/{token}/unlock`.
- An unknown, expired or revoked token, a disabled owner and a missing target all answer the same 404 page. An unknown
  token is logged (`public-link-not-found`) but neither counted against the address nor part of the ready-made fail2ban
  filter: a 256-bit token cannot be guessed, and any page or mail can make a visitor's browser request a dead link, so
  banning on it would let anyone get a visitor, or the owner, banned. A wrong password (`public-link-password-failed`) is
  counted against the address, like a failed sign-in, and against the link, whatever addresses it comes from; each lock
  has its settings. The password form refuses posts from other sites (`Sec-Fetch-Site`, `Origin`) before counting them.
  The security log replaces the token in the path with a short fingerprint, so that it never holds a working link.
- A correct password sets a cookie for that link only: `__Host-` prefix, HttpOnly, Secure, SameSite=Lax (the link is
  opened from another site), content protected by Data Protection and bound to the link id, lifetime a setting.
  Revoking the link makes the cookie useless.
- Links follow their target when a folder is moved or deleted, through the code that already does it for shares, and a
  link still naming a path where Tidhold creates or moves a folder is removed first (ADR 0009).
- The interface builds the full address from its own origin; the server never needs to know its public URL.

## Alternatives Considered

### Store the token so that the owner can copy the link again
- **Pros**: matches what Nextcloud does.
- **Cons**: anyone reading the database or a backup can open every link.
- **Why not**: creating a new link is cheap; the stored hash keeps backups harmless.

### Pages in the Svelte application
- **Pros**: one interface code base.
- **Cons**: a visitor downloads the whole application to fetch one file; the API would need anonymous routes.
- **Why not**: ADR 0001 already chose server pages for public links; they open fast on a phone and need no script.

### Count downloads only for requests that start at byte 0
- **Pros**: resumable downloads keep working.
- **Cons**: a client asking for bytes 1 to the end downloads the file without being counted.
- **Why not**: a download limit that can be skipped is worse than a download that restarts.

## Consequences

### Positive
- A leaked database or backup does not open any link; a guessed token is impossible and its attempts are logged.
- Visitors get a small page with no script, from the same process and the same security headers.

### Negative
- The full link cannot be shown again after creation.
- Interrupted downloads of a public link restart from the beginning.

### Risks
- A folder link exposes every file added to the folder later; the creation screen says so, and links expire.
- A file link serves whatever file is uploaded later at its path with "replace"; deleting the file removes the link.
- The number of links per user is checked before the new one is saved, so parallel requests of one user may go slightly
  over it; the excess is bounded by the requests in flight.
